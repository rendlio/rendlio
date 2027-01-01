namespace Rendlio.Ooxml.Tests;

/// <summary>FS-01 §6.10: which formats show TRUE and FALSE as a check box.</summary>
public sealed class CellCheckBoxesTests
{
    private const string Checkbox = """<bag type="Checkbox"/>""";
    private const string Controls = """<bag type="XFControls"><bagId k="CellControl">0</bagId></bag>""";
    private const string Complement = """<bag type="XFComplement"><bagId k="XFControls">1</bagId></bag>""";
    private const string Chain = Checkbox + Controls + Complement;

    /// <summary>The part as Excel writes it, and beside it what is no check box.</summary>
    [Theory]
    [InlineData(Chain, "<bagId>2</bagId>", 0, true)]
    [InlineData(Chain, "<bagId>1</bagId><bagId>2</bagId>", 1, true)]
    [InlineData(Chain, "<bagId>1</bagId><bagId>2</bagId>", 0, false)]
    [InlineData(Chain, "<bagId>2</bagId>", 1, false)]
    [InlineData("""<bag type="Other"/>""" + Controls + Complement, "<bagId>2</bagId>", 0, false)]

    // Numbers that lead nowhere, and a bag that names itself.
    [InlineData(Chain, "<bagId>99</bagId>", 0, false)]
    [InlineData(Chain, "<bagId>-1</bagId>", 0, false)]
    [InlineData(Chain, "<bagId>99999999999999999999</bagId>", 0, false)]
    [InlineData(Chain, "<bagId/>", 0, false)]
    [InlineData(Checkbox + """<bag type="XFControls"><bagId k="CellControl">1</bagId></bag>""" + Complement, "<bagId>2</bagId>", 0, false)]
    [InlineData("", "", 0, false)]
    public void A_format_names_an_entry_that_leads_to_a_check_box(string bags, string entries, int entry, bool expected)
    {
        StyleRunResult run = Run(Bags(bags, entries), Format(entry));

        run.Table.CellFormats[0].CheckBox.ShouldBeFalse("it names no entry");
        run.Table.CellFormats[1].CheckBox.ShouldBe(expected);
        run.Warnings.ShouldBeEmpty("the part is known, and is no W1009");
    }

    /// <summary>An extension of another kind says nothing of it, nor one without a number.</summary>
    [Theory]
    [InlineData("""<ext uri="{00000000-0000-0000-0000-000000000000}"><xfComplement i="0"/></ext>""")]
    [InlineData("""<ext uri="{C7286773-470A-42A8-94C5-96B5CB345126}"><other i="0"/></ext>""")]
    [InlineData("""<ext uri="{C7286773-470A-42A8-94C5-96B5CB345126}"><xfComplement/></ext>""")]
    [InlineData("""<ext uri="{C7286773-470A-42A8-94C5-96B5CB345126}"/>""")]
    public void Another_extension_is_no_check_box(string extension) =>
        Run(Bags(Chain, "<bagId>2</bagId>"), $"""<xf numFmtId="0"><extLst>{extension}</extLst></xf>""")
            .Table.CellFormats[1].CheckBox.ShouldBeFalse();

    /// <summary>The rest of the format is read behind the extension too.</summary>
    [Fact]
    public void The_format_keeps_what_else_it_states()
    {
        StyleRunResult run = Run(
            Bags(Chain, "<bagId>2</bagId>"),
            Format(0).Replace("<extLst>", """<alignment horizontal="right"/><extLst>""", StringComparison.Ordinal),
            """<xf numFmtId="9" applyNumberFormat="1"/>""");

        run.Table.CellFormats[1].Alignment.Horizontal.ShouldBe(Rendlio.Model.HorizontalAlignment.Right);
        run.Table.CellFormats[2].NumberFormatId.ShouldBe(9);
    }

    [Theory]
    [InlineData("<FeaturePropertyBags")]
    [InlineData("")]
    public void A_part_that_cannot_be_read_is_named_and_shows_no_check_box(string part)
    {
        StyleRunResult run = Run(part, Format(0));

        run.Table.CellFormats[1].CheckBox.ShouldBeFalse();
        run.Count(ParseWarnings.MalformedOptionalPart).ShouldBe(1);
    }

    private static string Format(int entry) => FormattableString.Invariant(
        $$"""<xf numFmtId="0"><extLst><ext uri="{C7286773-470A-42A8-94C5-96B5CB345126}" xmlns:xfpb="{{Namespace}}"><xfpb:xfComplement i="{{entry}}"/></ext></extLst></xf>""");

    private const string Namespace = "http://schemas.microsoft.com/office/spreadsheetml/2022/featurepropertybag";

    private static string Bags(string bags, string entries) =>
        $"""<FeaturePropertyBags xmlns="{Namespace}">{bags}<bag type="XFComplements" extRef="XFComplementsMapperExtRef"><a k="MappedFeaturePropertyBags">{entries}</a></bag></FeaturePropertyBags>""";

    private static StyleRunResult Run(string part, params string[] formats) => StyleRun.Build(TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/featurePropertyBag/featurePropertyBag.xml", "application/vnd.ms-excel.featurepropertybag+xml"))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook()),
        (
            "xl/_rels/workbook.xml.rels",
            TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "styles", "styles.xml"),
                Rel.Office("rId3", "styles", "featurePropertyBag/featurePropertyBag.xml") with
                {
                    Type = "http://schemas.microsoft.com/office/2022/11/relationships/FeaturePropertyBag",
                })),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
        (
            "xl/styles.xml",
            $"""<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">{StylePackage.CellFormats(["""<xf numFmtId="0"/>""", .. formats])}</styleSheet>"""),
        ("xl/featurePropertyBag/featurePropertyBag.xml", part)));
}
