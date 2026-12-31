using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §3.1 over a chartsheet part: which of its elements reach the model, which are passed over, and what
/// becomes of a part that is missing or broken.
/// </summary>
public sealed class ChartsheetReaderTests
{
    private const string SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Part = "xl/chartsheets/sheet1.xml";

    [Fact]
    public void The_sheets_own_setup_is_read_and_not_the_one_of_a_custom_view()
    {
        // A saved view of a chartsheet carries pageMargins, pageSetup and headerFooter of its own, before the
        // sheet's (CT_CustomChartsheetView). Only the sheet's print.
        Sheet chart = Read(
            """
            <customSheetViews><customSheetView guid="{00000000-0000-0000-0000-000000000001}"><pageMargins left="3" right="3" top="3" bottom="3" header="1" footer="1"/><pageSetup paperSize="8" orientation="portrait"/><headerFooter><oddHeader>&amp;CView</oddHeader></headerFooter></customSheetView></customSheetViews><pageMargins left="0.5" right="0.25" top="0.75" bottom="1" header="0.3" footer="0.4"/><pageSetup paperSize="9" orientation="landscape" firstPageNumber="7" useFirstPageNumber="1"/><headerFooter><oddHeader>&amp;CSheet</oddHeader></headerFooter><drawing r:id="rId1"/>
            """).Chart;

        PrintSettings print = chart.Print.ShouldNotBeNull();
        PageMargins margins = print.PageMargins.ShouldNotBeNull();
        (margins.Left, margins.Right, margins.Top, margins.Bottom).ShouldBe((0.5, 0.25, 0.75, 1.0));

        PageSetup setup = print.PageSetup.ShouldNotBeNull();
        (setup.PaperSize, setup.Orientation, setup.FirstPageNumber, setup.UseFirstPageNumber)
            .ShouldBe((9, "landscape", 7, true));
        print.HeaderFooter.ShouldNotBeNull().OddHeader.ShouldBe("&CSheet");
    }

    [Fact]
    public void A_view_that_states_a_setup_gives_none_to_a_sheet_that_states_none()
    {
        // FS-03 §5.2: a chartsheet without a pageSetup is landscape, so taking the view's would turn the page.
        Sheet chart = Read(
            """
            <customSheetViews><customSheetView guid="{00000000-0000-0000-0000-000000000001}"><pageSetup orientation="portrait"/></customSheetView></customSheetViews><drawing r:id="rId1"/>
            """).Chart;

        chart.Print?.PageSetup.ShouldBeNull();
        chart.Drawings.ShouldHaveSingleItem().Name.ShouldBe("Chart 1");
    }

    [Fact]
    public void What_the_schema_does_not_give_a_chartsheet_is_not_read()
    {
        // FS-03 §5: no scale, no fit, no centering and no breaks. Measured for the scale: Excel prints the same
        // page with one.
        PrintSettings print = Read(
            """
            <printOptions horizontalCentered="1" headings="1" gridLines="1"/><pageSetup scale="50" fitToWidth="2" fitToHeight="3" pageOrder="overThenDown" errors="blank" cellComments="atEnd" orientation="landscape" blackAndWhite="1" draft="1"/><rowBreaks count="1"><brk id="3" man="1"/></rowBreaks><colBreaks count="1"><brk id="2" man="1"/></colBreaks><drawing r:id="rId1"/>
            """).Chart.Print.ShouldNotBeNull();

        PageSetup setup = print.PageSetup.ShouldNotBeNull();
        (setup.Scale, setup.FitToWidth, setup.FitToHeight).ShouldBe((null, null, null));
        (setup.PageOrder, setup.Errors, setup.CellComments).ShouldBe((null, null, null));
        (setup.Orientation, setup.BlackAndWhite, setup.Draft).ShouldBe(("landscape", true, true));

        print.PrintOptions.ShouldBeNull();
        print.RowBreaks.ShouldBeEmpty();
        print.ColumnBreaks.ShouldBeEmpty();
        print.FitToPage.ShouldBeNull();
    }

    [Fact]
    public void The_pictures_of_its_header_and_footer_are_read_as_those_of_a_worksheet()
    {
        (Sheet chart, _) = Read("<headerFooter><oddHeader>&amp;C&amp;G</oddHeader></headerFooter><drawing r:id=\"rId1\"/><legacyDrawingHF r:id=\"rId2\"/>");

        chart.HeaderPictures.ShouldHaveSingleItem()
            .ShouldBe(new HeaderFooterPicture("CH", 60.0, 30.0, PictureSource.Embedded, "xl/media/image1.png"));
    }

    [Fact]
    public void A_protected_chartsheet_says_so_and_a_background_picture_is_flagged()
    {
        // FS-01 §4.9 and FS-03 §10 state both per sheet, and a chartsheet is a sheet.
        (Sheet chart, CompatibilityReport report) = Read(
            """
            <sheetProtection content="1" objects="1"/><drawing r:id="rId1"/><picture r:id="rId9"/>
            """);

        chart.Detections.Background.ShouldBeTrue();
        report.Warnings.Where(static warning => warning.Code == ParseWarnings.ProtectionPresent)
            .ShouldHaveSingleItem().Location.ShouldNotBeNull().Sheet.ShouldBe("Chart");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_margins_and_the_frame_are_the_same_numbers_under_any_culture(string culture)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Sheet chart = Read(
                """
                <pageMargins left="0.45" right="0.5" top="1.25" bottom="0.5" header="0.3" footer="0.3"/><drawing r:id="rId1"/>
                """).Chart;

            PageMargins margins = chart.Print.ShouldNotBeNull().PageMargins.ShouldNotBeNull();
            (margins.Left, margins.Top).ShouldBe((0.45, 1.25));
            chart.Drawings.ShouldHaveSingleItem().Anchor.Extent.ShouldBe(new EmuVector(8_229_600, 5_486_400));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_missing_chartsheet_part_is_W1003_at_exit_3()
    {
        // FS-01 §1.1's "missing sheet target", which a chartsheet's is as much as a worksheet's.
        GraphRunResult result = GraphRun.Build(
            TestPackage.WithWorkbookRels([Rel.Office("rId1", "chartsheet", "chartsheets/ghost.xml")]));

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);
        string message = result.Warning(ParseWarnings.RequiredPartMissing).Message;
        message.ShouldContain("xl/chartsheets/ghost.xml");
        message.ShouldContain("chartsheet target");
    }

    [Fact]
    public void A_broken_chartsheet_part_is_W1004_and_not_a_sheet_without_a_page()
    {
        // FS-01 §1.4: a sheet the workbook names is required, so a part that ends in the middle ends the run.
        InvalidContainerException refused = Should.Throw<InvalidContainerException>(
            static () => Read("""<drawing r:id="rId1"/><pageSetup """));

        refused.Fault.Code.ShouldBe(ParseWarnings.MalformedRequiredPart);
    }

    private static (Sheet Chart, CompatibilityReport Report) Read(string body)
    {
        using var stream = new MemoryStream(Package(body), writable: false);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);

        Sheet chart = WorkbookIntakeReader.Read(package, graph, governor, report).Workbook.Sheets
            .Single(static sheet => sheet.Kind == SheetKind.Chartsheet);
        return (chart, GraphRun.Seal(report));
    }

    /// <summary>A workbook of one chartsheet, whose drawing holds one chart of 648 by 432 points.</summary>
    private static byte[] Package(string body) => TestPackage.Of(
        ("[Content_Types].xml", TestPackage.ContentTypes(
            ("/xl/workbook.xml", TestPackage.WorkbookType),
            ("/" + Part, SheetPartContentTypes.Chartsheet))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", $"""<workbook xmlns="{SpreadsheetMl}" xmlns:r="{Office}"><sheets><sheet name="Chart" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
        ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "chartsheet", "chartsheets/sheet1.xml"))),
        (Part, $"""<chartsheet xmlns="{SpreadsheetMl}" xmlns:r="{Office}">{body}</chartsheet>"""),
        ("xl/chartsheets/_rels/sheet1.xml.rels", TestPackage.Rels(
            Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"),
            Rel.Office("rId2", "vmlDrawing", "../drawings/vmlDrawing1.vml"))),
        ("xl/drawings/vmlDrawing1.vml", """
            <xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office"><v:shape id="CH" style="width:60pt;height:30pt"><v:imagedata o:relid="rId1"/></v:shape></xml>
            """),
        ("xl/drawings/_rels/vmlDrawing1.vml.rels", TestPackage.Rels(Rel.Office("rId1", "image", "../media/image1.png"))),
        ("xl/media/image1.png", "logo"),
        ("xl/drawings/drawing1.xml", $"""
            <xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="8229600" cy="5486400"/><xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="Chart 1"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:r="{Office}" r:id="rId1"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:absoluteAnchor></xdr:wsDr>
            """),
        ("xl/drawings/_rels/drawing1.xml.rels", TestPackage.Rels(Rel.Office("rId1", "chart", "../charts/chart1.xml"))),
        ("xl/charts/chart1.xml", """<c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea/></c:chart></c:chartSpace>"""));
}
