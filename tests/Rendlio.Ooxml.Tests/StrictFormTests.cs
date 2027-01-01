using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// What the strict form of the format writes in its own way, read as Excel 16.0.20625 reads it (FS-01
/// §2.3 and §4.4; measured on 30 December 2026). The page of a workbook that Excel saved in that form is
/// <c>Rendlio.Engine.Tests.StrictFormConversionTests</c>' subject.
/// </summary>
public sealed class StrictFormTests
{
    private const string Mc = OoxmlNamespaces.MarkupCompatibility;
    private const string StrictMain = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string StrictDrawing = "http://purl.oclc.org/ooxml/drawingml/spreadsheetDrawing";

    /// <summary>
    /// The text of a <c>t="d"</c> cell and the number Excel makes of it: in a common workbook of the 1900
    /// system and of the 1904 system, and in a strict one of each. A null is a text we keep as it is.
    /// </summary>
    public static TheoryData<string, double?, double?, double?, double?> DateTexts => new()
    {
        // Dates. The strict 1900 system counts straight from 30 December 1899, and has no 29 February 1900.
        { "2026-12-31", 46_387, 44_925, 46_387, 44_925 },
        { "9999-12-31", 2_958_465, 2_957_003, 2_958_465, 2_957_003 },
        { "1904-01-02", 1_463, 1, 1_463, 1 },
        { "1904-01-01", 1_462, 0, 1_462, 0 },
        { "1900-03-01", 61, null, 61, 0 },
        { "1900-02-28", 59, null, 60, 0 },
        { "1900-01-05", 5, null, 6, 0 },
        { "1900-01-01", 1, null, 2, 0 },
        { "1899-12-31", null, null, 1, 0 },
        { "1899-12-30", null, null, 0, 0 },

        // Before the first day a common workbook has no date and a strict one has 0.
        { "1899-12-29", null, null, 0, 0 },
        { "0001-01-01", null, null, 0, 0 },
        { "1899-12-31T06:00:00", null, null, 1.25, 0 },
        { "1899-12-29T18:00:00", null, null, 0, 0 },
        { "1903-12-31T12:00:00", 1_461.5, null, 1_461.5, 0 },

        // Dates with a time, by any part of it, and in UTC.
        { "2026-12-31T18:00:00", 46_387.75, 44_925.75, 46_387.75, 44_925.75 },
        { "2026-12-31T18:00:00.000", 46_387.75, 44_925.75, 46_387.75, 44_925.75 },
        { "2026-12-31T18:00", 46_387.75, 44_925.75, 46_387.75, 44_925.75 },
        { "2026-12-31T18", 46_387.75, 44_925.75, 46_387.75, 44_925.75 },
        { "2026-12-31T24:00:00", 46_388, 44_926, 46_388, 44_926 },
        { "2026-12-31T18:00:00Z", 46_387.75, 44_925.75, 46_387.75, 44_925.75 },
        { "2026-12-31Z", 46_387, 44_925, 46_387, 44_925 },
        { "2026-03-01T06:05:04.24999992828816150", 46_082.253521412036, 44_620.253521412036, 46_082.253521412036, 44_620.253521412036 },

        // A time alone. In a strict workbook it stands on 30 December 1899, which the 1904 system has not got.
        { "12:00:00", 0.5, 0.5, 0.5, 0 },
        { "08:15:01", 0.3437615740740741, 0.3437615740740741, 0.3437615740740741, 0 },
        { "24:00:00", 1, 1, 1, 0 },
        { "18:00:00Z", 0.75, 0.75, 0.75, 0 },
        { "12:00:00.123", 0.5000014236111111, 0.5000014236111111, 0.5000014236111111, 0 },

        // With more than three decimals it leaves there what it has beyond a whole 128th of a day.
        { "00:01:46.66665792000000675", 0.0012345678, 0.0012345678, 0.0012345678, 0.0012345678 },
        { "23:59:59.91359999999751600", 0.999999, 0.999999, 0.999999, 0.0078114999999999713 },
        { "18:00:00.00000000000000000", 0.75, 0.75, 0.75, 0 },

        // Durations. A 1904 workbook of either form puts them 1,462 days on, without their whole days.
        { "PT12H0M0.000S", 0.5, 1_462.5, 0.5, 1_462.5 },
        { "PT30H15M0.000S", 1.2604166666666667, 1_462.2604166666667, 1.2604166666666667, 1_462.2604166666667 },
        { "PT2160M0.000S", 1.5, 1_462.5, 1.5, 1_462.5 },
        { "PT129600.000S", 1.5, 1_462.5, 1.5, 1_462.5 },
        { "PT25H61M61S", 1.0847337962962964, 1_462.0847337962962, 1.0847337962962964, 1_462.0847337962962 },
        { "PT6H30S", 0.25034722222222222, 1_462.2503472222222, 0.25034722222222222, 1_462.2503472222222 },
        { "PT90M", 0.0625, 1_462.0625, 0.0625, 1_462.0625 },
        { "PT0.500S", 5.787037037037037e-06, 1_462.000005787037, 5.787037037037037e-06, 1_462.000005787037 },
        { "P1D", 1, 1_462, 1, 1_462 },
        { "P1DT6H", 1.25, 1_462.25, 1.25, 1_462.25 },
        { "PT99999999H", 4_166_666.625, 1_462.625, 4_166_666.625, 1_462.625 },

        // Up to three decimals count the thousandths of a second, more are rounded to them.
        { "PT0.5S", 5.787037037037037e-08, 1_462.0000000578704, 5.787037037037037e-08, 1_462.0000000578704 },
        { "PT0H0M1.25S", 1.1863425925925926e-05, 1_462.0000118634259, 1.1863425925925926e-05, 1_462.0000118634259 },
        { "PT0H0M1.2500S", 1.4467592592592593e-05, 1_462.0000144675926, 1.4467592592592593e-05, 1_462.0000144675926 },
        { "PT0H0M1.0005S", 1.1585648148148148e-05, 1_462.0000115856481, 1.1585648148148148e-05, 1_462.0000115856481 },
        { "PT0H0M1.9999S", 2.3148148148148147e-05, 1_462.0000231481481, 2.3148148148148147e-05, 1_462.0000231481481 },
    };

    /// <summary>What Excel opens no workbook for, in either form, and what it reads and we keep as a text.</summary>
    public static TheoryData<string> NoDateTexts =>
    [
        // Excel does not open the workbook.
        "2026-12-31T18:00:00.000+02:00", "2026-12-31T18:00:00-00:00", "2026-12-31 18:00:00", "2026-12-31t18:00:00",
        "2026-12-31T1800", "2026-12-31T18:00:00.", "2026-12-31T24:00:01", "2026-12", "2026", "2026-02-30", "2026-1-1",
        "2026-365", "02026-12-31", "-2026-12-31", "+2026-12-31", "10000-01-01", "31.12.2026", "18:00", "12:60:00",
        "12:00:60", "25:00:00", "T18:00:00", "46387", "0", "abc", "TRUE", "P", "PT", "P1M", "P1Y", "P1W",
        "P0Y0M1DT0H0M0S", "P1Y2M3DT4H5M6S", "-PT6H0M0.000S", "PT1.5H", "PT6HM", "PT6H0M0.000", "PT6H0M0,5S", "pt6h",
        "PT0H0M99999999999S", "PT0H0M2147483648S",

        // Excel reads these, nothing that we know of writes them.
        "20261231", "180000", "20261231T180000", "2026-12-31T", "2026-12-31T18:00:00,5",

        // Made to hurt.
        "", "Z", "PT999999999999999999999999999999H", "PTS", "PT.5S", "PT5.S", "P-1D", "PT-1H", "PT٣H", "٢٠٢٦-12-31",
        "2026-12-31T18:00:00.٣", "12:00:00.5.5",
    ];

    [Theory]
    [MemberData(nameof(DateTexts))]
    public void A_date_text_is_the_number_Excel_makes_of_it(
        string text,
        double? date1900,
        double? date1904,
        double? strict1900,
        double? strict1904)
    {
        Read(text, DateSystem.Date1900, date1900);
        Read(text, DateSystem.Date1904, date1904);
        Read(text, DateSystem.Strict1900, strict1900);
        Read(text, DateSystem.Strict1904, strict1904);

        static void Read(string text, DateSystem system, double? excel)
        {
            double? serial = IsoDateText.Serial(text, system);
            serial.HasValue.ShouldBe(excel.HasValue, $"{text} in {system}: {serial}");
            if (excel is { } value)
            {
                // Excel's own reader ends in the last bit or two; half a millionth of a second is none.
                serial!.Value.ShouldBe(value, 5e-12, $"{text} in {system}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(NoDateTexts))]
    public void A_text_that_is_no_date_is_none_in_any_system(string text)
    {
        foreach (DateSystem system in Enum.GetValues<DateSystem>())
        {
            IsoDateText.Serial(text, system).ShouldBeNull(system.ToString());
        }
    }

    [Fact]
    public void A_text_of_any_length_ends()
    {
        string digits = new('9', 200_000);

        IsoDateText.Serial("12:00:00." + digits, DateSystem.Strict1904).ShouldNotBeNull().ShouldBeInRange(0, 1.0 / 128);
        IsoDateText.Serial("PT0." + digits + "S", DateSystem.Date1900).ShouldNotBeNull().ShouldBeInRange(0, 1.2e-5);
        IsoDateText.Serial("PT" + digits + "S", DateSystem.Date1900).ShouldBeNull();
        IsoDateText.Serial("P" + digits + "D", DateSystem.Date1900).ShouldBeNull();
    }

    /// <summary>
    /// Excel asks one attribute which calendar it is, <c>workbook/@conformance</c>. The names of the
    /// elements do not decide, and <c>workbookPr/@dateCompatibility</c>, which it writes too, does not.
    /// </summary>
    [Theory]
    [InlineData(StrictMain, "conformance=\"strict\"", "dateCompatibility=\"0\"", DateSystem.Strict1900)]
    [InlineData(StrictMain, "conformance=\"strict\"", "date1904=\"1\"", DateSystem.Strict1904)]
    [InlineData(StrictMain, "conformance=\"strict\"", "dateCompatibility=\"1\"", DateSystem.Strict1900)]
    [InlineData(OoxmlNamespaces.SpreadsheetMl, "conformance=\"strict\"", "", DateSystem.Strict1900)]
    [InlineData(StrictMain, "", "dateCompatibility=\"0\"", DateSystem.Date1900)]
    [InlineData(StrictMain, "conformance=\"transitional\"", "date1904=\"1\"", DateSystem.Date1904)]
    [InlineData(OoxmlNamespaces.SpreadsheetMl, "", "", DateSystem.Date1900)]
    public void The_calendar_is_the_strict_one_where_the_workbook_says_that_it_conforms(
        string main,
        string conformance,
        string properties,
        DateSystem expected)
    {
        WorksheetRunResult run = WorksheetRun.Build(Package(
            main,
            conformance,
            $"<workbookPr {properties}/>",
            """<row r="1"><c r="A1" t="d"><v>1900-02-28</v></c></row>"""));

        run.Workbook.ShouldNotBeNull().DateSystem.ShouldBe(expected);
        double? serial = expected switch
        {
            DateSystem.Strict1900 => 60,
            DateSystem.Strict1904 => 0,
            DateSystem.Date1900 => 59,
            _ => null,
        };
        Cell cell = run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
        (cell.Value as CellValue.Number)?.Value.ShouldBe(serial!.Value);
        (cell.Value is CellValue.Number).ShouldBe(serial.HasValue);
        run.Count(ParseWarnings.IsoDateOutOfRange).ShouldBe(serial.HasValue ? 0 : 1);
    }

    [Fact]
    public void Every_strict_name_is_read_as_its_common_one_on_elements_attributes_and_prefixes()
    {
        foreach ((string common, string strict) in (ReadOnlySpan<(string, string)>)
            [
                ("http://schemas.openxmlformats.org/spreadsheetml/2006/main", "http://purl.oclc.org/ooxml/spreadsheetml/main"),
                ("http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships"),
                ("http://schemas.openxmlformats.org/drawingml/2006/main", "http://purl.oclc.org/ooxml/drawingml/main"),
                ("http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing", "http://purl.oclc.org/ooxml/drawingml/spreadsheetDrawing"),
                ("http://schemas.openxmlformats.org/drawingml/2006/chart", "http://purl.oclc.org/ooxml/drawingml/chart"),
                ("http://schemas.openxmlformats.org/drawingml/2006/diagram", "http://purl.oclc.org/ooxml/drawingml/diagram"),
                ("http://schemas.openxmlformats.org/officeDocument/2006/math", "http://purl.oclc.org/ooxml/officeDocument/math"),
            ])
        {
            // The common name works as before; both are asked for by the common one.
            foreach (string written in (string[])[common, strict])
            {
                using var inner = XmlReader.Create(new StringReader($"""<x:root xmlns:x="{written}" x:a="1" a="2"/>"""));
                using XmlReader reader = AlternateContent.CreateReader(inner, static () => { });
                reader.Read().ShouldBeTrue();
                reader.NamespaceURI.ShouldBe(common);
                reader.LookupNamespace("x").ShouldBe(common);
                reader.GetAttribute("a", common).ShouldBe("1", written);
                reader["a", common].ShouldBe("1", written);
                reader.GetAttribute("a").ShouldBe("2");
                reader.MoveToAttribute("a", common).ShouldBeTrue(written);
                reader.NamespaceURI.ShouldBe(common);
                reader.Value.ShouldBe("1");
            }
        }
    }

    [Fact]
    public void The_two_forms_mix_element_by_element()
    {
        // Excel opens a strict sheet with common rows in a common workbook, and the reverse.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                new Rel("rId1", StrictRelationships + "/worksheet", "worksheets/sheet1.xml"))),
            (
                "xl/worksheets/sheet1.xml",
                $"""
                <worksheet xmlns="{StrictMain}" xmlns:c="{OoxmlNamespaces.SpreadsheetMl}"><sheetData>
                <c:row r="1"><c r="A1"><c:v>7</c:v></c></c:row><row r="2"><c:c r="A2"><v>8</v></c:c></row>
                </sheetData></worksheet>
                """));

        WorksheetRunResult run = WorksheetRun.Build(container);

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Rows.Select(static row => row.Cells.ShouldHaveSingleItem().Value)
            .ShouldBe([new CellValue.Number(7), new CellValue.Number(8)]);
    }

    /// <summary>
    /// Excel puts the notes and the pictures of a header into a branch for VML, without an alternative.
    /// </summary>
    [Fact]
    public void In_a_sheet_a_branch_for_VML_is_taken()
    {
        byte[] container = TestPackage.WithWorksheetBody(
            $"""
            <sheetData/><mc:AlternateContent><mc:Choice xmlns:v="{OoxmlNamespaces.Vml}" Requires="v"><legacyDrawing r:id="rId1"/></mc:Choice></mc:AlternateContent>
            """,
            [Rel.Office("rId1", "vmlDrawing", "../drawings/vmlDrawing1.vml")],
            ("xl/drawings/vmlDrawing1.vml", "<xml/>"));

        WorksheetRunResult run = WorksheetRun.Build(container);

        run.Only.LegacyDrawingRelationshipId.ShouldBe("rId1");
        run.HasFeature(Features.F_PARSE_McCompat, FeatureStatus.Skipped).ShouldBeFalse();
    }

    /// <summary>
    /// In a drawing the empty branch says that a program with VML has the note already. The Fallback beside
    /// it is a box Excel does not print.
    /// </summary>
    [Theory]
    [InlineData("""<mc:Choice xmlns:v="urn:schemas-microsoft-com:vml" Requires="v"/>""", "")]
    [InlineData("""<mc:Choice xmlns:v="urn:schemas-microsoft-com:vml" Requires="v"></mc:Choice>""", "")]
    [InlineData("""<mc:Choice xmlns:v="urn:schemas-microsoft-com:vml" Requires="v"> <!-- --> </mc:Choice>""", "")]

    // With something in it Excel takes the Fallback, and one that asks for more than VML is not this case.
    [InlineData("""<mc:Choice xmlns:v="urn:schemas-microsoft-com:vml" Requires="v"><xdr:x/></mc:Choice>""", "Note")]
    [InlineData("""<mc:Choice xmlns:v="urn:schemas-microsoft-com:vml" xmlns:q="urn:q" Requires="v q"/>""", "Note")]
    [InlineData("""<mc:Choice xmlns:v="urn:other" Requires="v"/>""", "Note")]
    [InlineData("""<mc:Choice Requires="v"/>""", "Note")]
    [InlineData("""<mc:Choice Requires=" "/>""", "Note")]
    public void In_a_drawing_an_empty_branch_for_VML_stands_for_its_fallback(string choice, string frames)
    {
        string body = $"""
            <mc:AlternateContent xmlns:mc="{Mc}">{choice}<mc:Fallback>{Shape(1025, "Note")}</mc:Fallback></mc:AlternateContent>{Shape(2, "Box")}
            """;

        string.Join(' ', Frames(body).Select(static frame => frame.Name)).ShouldBe($"{frames} Box".Trim());
    }

    /// <summary>
    /// A strict drawing has a shape for every control and embedded object, by the id the sheet gives the
    /// object, and mostly without another mark: Excel draws the object where the shape is, and not the shape.
    /// The mark of a copied sheet names the shape of the first one.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("""<a:extLst><a:ext uri="u"><a14:compatExt spid="_x0000_s7"/></a:ext></a:extLst>""")]
    public void The_double_of_a_control_or_an_embedded_object_is_no_shape_of_its_own(string mark)
    {
        const string group = """
            <xdr:twoCellAnchor><xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="4" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr/>
            <xdr:sp><xdr:nvSpPr><xdr:cNvPr id="1027" name="Grouped"/><xdr:cNvSpPr/></xdr:nvSpPr></xdr:sp>
            <xdr:sp><xdr:nvSpPr><xdr:cNvPr id="5" name="Member"/><xdr:cNvSpPr/></xdr:nvSpPr></xdr:sp>
            </xdr:grpSp><xdr:clientData/></xdr:twoCellAnchor>
            """;
        byte[] container = TestPackage.WithWorksheetBody(
            """
            <sheetData/><drawing r:id="rId1"/>
            <legacyDrawing r:id="rId2"/>
            <oleObjects><oleObject progId="Package" shapeId="1026"><objectPr r:id="rId3"/></oleObject></oleObjects>
            <controls><control shapeId="1025" r:id="rId4" name="Tick"/><control shapeId=" 1027 " r:id="rId4" name="In a group"/></controls>
            """,
            [
                Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"),
                Rel.Office("rId2", "vmlDrawing", "../drawings/vmlDrawing1.vml"),
                Rel.Office("rId3", "image", "../media/image1.png"),
                Rel.Office("rId4", "ctrlProp", "../ctrlProps/ctrlProp1.xml"),
            ],
            ("xl/media/image1.png", "a picture"),
            ("xl/ctrlProps/ctrlProp1.xml", "<formControlPr/>"),
            (
                "xl/drawings/vmlDrawing1.vml",
                """
                <xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:x="urn:schemas-microsoft-com:office:excel"><v:shapetype id="t"/>
                <v:shape id="_x0000_s1026" type="#t"><x:ClientData ObjectType="Pict"/></v:shape></xml>
                """),
            (
                "xl/drawings/drawing1.xml",
                Drawing(Shape(2, "Box") + Shape(1025, "Tick", mark) + Shape(1026, "Object", mark) + Shape(1028, "Late") + Shape(null, "No id") + group)));

        IReadOnlyList<DrawingFrame> frames = WorksheetRun.Build(container).Only.Sheet.Drawings;

        frames.Select(static frame => frame.Name).ShouldBe(["Box", "Tick", "Object", "Late", "No id", "Group"]);
        frames[1].Kind.ShouldBe(DrawingFrameKind.FormControl);
        frames[2].Kind.ShouldBe(DrawingFrameKind.EmbeddedObject);
        frames[2].ImagePartName.ShouldBe("xl/media/image1.png");
        frames[^1].Content.ShouldBeOfType<GroupContent>().Members
            .Select(static member => (member.Name, member.Embedded?.Kind))
            .ShouldBe([("Grouped", DrawingFrameKind.FormControl), ("Member", null)]);
    }

    /// <summary>Either name of a side in either form, for a cell's border and for a rule's.</summary>
    [Theory]
    [InlineData("left", "right")]
    [InlineData("start", "end")]
    public void Start_and_end_are_the_left_and_the_right_side_of_a_border(string left, string right)
    {
        string border = $"""
            <border><{left} style="thick"><color rgb="FFC00000"/></{left}><{right} style="thin"><color rgb="FF0050A0"/></{right}></border>
            """;
        StyleTable table = StyleRun.Build(StylePackage.With(
            $"""<borders count="1">{border}</borders>{StylePackage.CellFormats(1)}<dxfs count="1"><dxf>{border}</dxf></dxfs>""")).Table;

        BorderRecord cell = table.Borders.ShouldHaveSingleItem();
        cell.Left.ShouldBe(new BorderEdge(BorderStyle.Thick, new Rgba(0xC00000FF)));
        cell.Right.ShouldBe(new BorderEdge(BorderStyle.Thin, new Rgba(0x0050A0FF)));

        DxfRecord rule = table.DifferentialFormats.ShouldHaveSingleItem();
        rule.Border.ShouldNotBeNull().Left.ShouldBe(cell.Left);
        rule.Border.Right.ShouldBe(cell.Right);
    }

    [Theory]
    [InlineData("60000", 60_000)]
    [InlineData("60%", 60_000)]
    [InlineData("0%", 0)]
    [InlineData("-25%", -25_000)]
    [InlineData("+25%", 25_000)]
    [InlineData("33.333%", 33_333)]
    [InlineData("33.3335%", 33_334)]
    [InlineData("-33.3335%", -33_334)]
    [InlineData(".5%", 500)]
    [InlineData("2147483%", 2_147_483_000)]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("%", null)]
    [InlineData("-%", null)]
    [InlineData("50 %", null)]
    [InlineData(" 50%", null)]
    [InlineData("50%%", null)]
    [InlineData("0.5", null)]
    [InlineData("1e3%", null)]
    [InlineData("1,5%", null)]
    [InlineData("NaN%", null)]
    [InlineData("2147484%", null)]
    [InlineData("99999999999999999999999999999999999999999%", null)]
    [InlineData("3000000000", null)]
    public void A_percentage_is_read_in_both_spellings(string? text, int? thousandths) =>
        DrawingMlPercentage.Read(text).ShouldBe(thousandths);

    /// <summary>A percentage and a date of the file are not the computer's: §7.</summary>
    [Fact]
    public void Percentages_and_dates_are_read_alike_on_a_computer_of_another_language()
    {
        CultureInfo own = CultureInfo.CurrentCulture;
        var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        other.NumberFormat.NumberDecimalSeparator = ",";
        other.NumberFormat.NumberGroupSeparator = ".";
        other.NumberFormat.NegativeSign = "!";
        other.DateTimeFormat.DateSeparator = "/";
        other.DateTimeFormat.TimeSeparator = ".";
        try
        {
            CultureInfo.CurrentCulture = other;
            (-0.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!0,5", "the culture is another one");

            DrawingMlPercentage.Read("33.5%").ShouldBe(33_500);
            DrawingMlPercentage.Read("-25%").ShouldBe(-25_000);
            DrawingMlPercentage.Read("-25000").ShouldBe(-25_000);
            DrawingMlPercentage.Read("33,5%").ShouldBeNull();
            IsoDateText.Serial("2026-12-31T18:00:00.000", DateSystem.Strict1900).ShouldBe(46_387.75);
            IsoDateText.Serial("PT30H0M0.000S", DateSystem.Strict1900).ShouldBe(1.25);
            IsoDateText.Serial("12:00:00,5", DateSystem.Strict1900).ShouldBeNull();
        }
        finally
        {
            CultureInfo.CurrentCulture = own;
        }
    }

    private static byte[] Package(string main, string conformance, string properties, string rows) => TestPackage.Of(
        ("[Content_Types].xml", TestPackage.ContentTypes(
            ("/xl/workbook.xml", TestPackage.WorkbookType),
            ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        (
            "xl/workbook.xml",
            $"""<workbook xmlns="{main}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}" {conformance}>{properties}<sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
        ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
        ("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="{main}"><sheetData>{rows}</sheetData></worksheet>"""));

    private static string Drawing(string body) =>
        $"""<xdr:wsDr xmlns:xdr="{StrictDrawing}" xmlns:a="http://purl.oclc.org/ooxml/drawingml/main" xmlns:a14="{OoxmlNamespaces.DrawingMl2010}">{body}</xdr:wsDr>""";

    private static string Shape(int? id, string name, string mark = "") =>
        $"""
        <xdr:twoCellAnchor><xdr:sp><xdr:nvSpPr><xdr:cNvPr {(id is null ? "" : $"id=\"{id}\"")} name="{name}">{mark}</xdr:cNvPr><xdr:cNvSpPr/></xdr:nvSpPr></xdr:sp><xdr:clientData/></xdr:twoCellAnchor>
        """;

    private static IReadOnlyList<DrawingFrame> Frames(string body)
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        using var inner = XmlReader.Create(new StringReader(Drawing(body)));
        using XmlReader reader = AlternateContent.CreateReader(inner, static () => { });
        return DrawingReader.Parse(
            reader,
            new ReportBuilder(ParseWarnings.Messages),
            ReportLocation.ForObject(null, "xl/drawings/drawing1.xml"),
            "Sheet1",
            governor,
            static _ => null);
    }
}
