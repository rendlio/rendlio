using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §15 over workbooks made in memory: a page at another size, and the end that is set to the number of
/// areas. Everything else is <see cref="LinksFixtureTests"/>'.
/// </summary>
public sealed class LinkLayerTests
{
    private const string Shop = "https://shop.example/";

    [Fact]
    public void An_area_takes_the_size_its_page_is_printed_at()
    {
        // Half the size, and the text of B2 runs over into C2.
        Sheet sheet = TestSheets.Of(
            rows: [TestSheets.PlainRow(2, TestSheets.Text("B2", "a text that needs more room than its cell has"), TestSheets.Text("F2", "x"))],
            columns: [TestSheets.ColumnsOfWidth(1, 6, 10.0)]) with
        {
            Hyperlinks = [Link("A1", "A1"), Link("B2", "B2")],
            Print = Scaled(50),
        };

        (LayoutResult result, _) = Layout(sheet);
        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();
        IrLink[] links = [.. page.Links.ShouldNotBeNull()];
        IrTextOp text = page.Ops.OfType<IrTextOp>().First();
        IrRect cell = links[0].Rect;

        links.Length.ShouldBe(2);
        cell.X.ShouldBe(36.0);
        cell.Y.ShouldBe(36.0);
        links[1].Rect.X.ShouldBe(cell.X + cell.W, 1e-9);
        links[1].Rect.Y.ShouldBe(cell.Y + cell.H, 1e-9);
        links[1].Rect.H.ShouldBe(cell.H, 1e-9);
        (links[1].Rect.X + links[1].Rect.W).ShouldBe(text.XPt + text.Glyphs.Sum(static glyph => glyph.AdvPt), 1e-9);
        links[1].Rect.W.ShouldBeGreaterThan(cell.W);
    }

    [Fact]
    public void A_document_has_no_more_areas_than_its_limit_and_the_report_says_so()
    {
        // 60,800 links of different cells, each on both pages of the sheet.
        Sheet sheet = TestSheets.Of(rows: [.. Enumerable.Range(1, 100).Select(static row => TestSheets.PlainRow(row, TestSheets.Number("A" + row, row)))]) with
        {
            Hyperlinks =
            [
                .. from top in Enumerable.Range(1, 40)
                   from bottom in Enumerable.Range(61, 40)
                   from right in Enumerable.Range(1, 38)
                   select new Hyperlink(new CellRange(new CellRef(top, 1), new CellRef(bottom, right)), Shop, null, null),
            ],
            Print = Scaled(100),
        };

        (LayoutResult result, CompatibilityReport report) = Layout(sheet);

        result.Ir.Pages.Count.ShouldBe(2);
        result.Ir.Pages.Sum(static page => page.Links!.Count).ShouldBe(LinkLayer.MaxAreas);
        FeatureEntry entry = report.Features.Single(static entry =>
            entry.Id == Features.F_PARSE_Hyperlinks && entry.Status == FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ShouldBe(ReportLocation.ForSheet("Sheet1"));
        entry.Detail.ShouldBe(HyperlinkDetails.AddressNotWorkedOut);
    }

    [Fact]
    public void A_sheet_with_more_links_than_that_says_so_in_a_diagnose_as_well()
    {
        Sheet sheet = TestSheets.Of() with { Hyperlinks = [.. Enumerable.Repeat(Link("A1", "a"), LinkLayer.MaxAreas + 1)] };
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        LinkLayer.Classify(sheet, Workbook(sheet), report);

        IReadOnlyList<FeatureEntry> features = LayoutReport.Seal(report).Features;
        features.Single(static entry => entry.Status == FeatureStatus.Rendered).Count.ShouldBe(LinkLayer.MaxAreas);
        features.Single(static entry => entry.Status == FeatureStatus.Approximated).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("HYPERLINK")]
    [InlineData("HYPERLINK(")]
    [InlineData("HYPERLINK()")]
    [InlineData("HYPERLINK(\"https://shop.example/)")]
    [InlineData("HYPERLINK(\"a\"\",\"b\")")]
    [InlineData("HYPERLINK((((((((((((((((((A1))))))))))))))))))")]
    [InlineData("HYPERLINK(XFE1,\"x\")")]
    [InlineData("HYPERLINK(A1048577,\"x\")")]
    [InlineData("HYPERLINK(A99999999999,\"x\")")]
    [InlineData("HYPERLINK(Missing!A1,\"x\")")]
    [InlineData("HYPERLINK('!A1,\"x\")")]
    [InlineData("HYPERLINK(!,\"x\")")]
    [InlineData("HYPERLINK($,\"x\")")]
    [InlineData("HYPERLINK({1,2},\"x\")")]
    [InlineData("HYPERLINK(&,\"x\")")]
    [InlineData("))HYPERLINK((")]
    [InlineData("IF(HYPERLINK)")]
    public void A_formula_that_is_none_is_read_without_harm(string formula)
    {
        Sheet sheet = TestSheets.Of(rows: [TestSheets.PlainRow(1, TestSheets.Number("B1", 5))]);
        LinkTargets targets = new([sheet], []);
        CellRef cell = new(1, 2);

        targets.Of(sheet, new LinkFormula(cell, formula, cell)).Verdict.ShouldBeOneOf(LinkVerdict.Unknown, LinkVerdict.NotAllowed, LinkVerdict.NoLink);
    }

    [Fact]
    public void A_formula_that_was_filled_past_the_edge_of_the_sheet_names_no_cell()
    {
        // Written for B2 and filled to the left and upwards: A1 would have to become the cell before it.
        Sheet sheet = TestSheets.Of(rows: [TestSheets.PlainRow(1, TestSheets.Number("A1", 5))]);
        LinkTargets targets = new([sheet], []);

        targets.Of(sheet, new LinkFormula(new CellRef(1, 1), "HYPERLINK(A1,\"x\")", new CellRef(2, 2))).Verdict.ShouldBe(LinkVerdict.Unknown);
        targets.Of(sheet, new LinkFormula(new CellRef(1, 1), "HYPERLINK($A$1,\"x\")", new CellRef(2, 2))).Verdict.ShouldBe(LinkVerdict.NotAllowed);
    }

    private static Hyperlink Link(string cell, string name) => new(TestSheets.Range(cell, cell), Shop + name, null, null);

    private static WorkbookModel Workbook(Sheet sheet) => new(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

    private static PrintSettings Scaled(int percent) => new(
        FitToPage: null,
        new PageSetup(9, null, null, null, percent, null, null, null, null, null, null, null, null, null),
        PrintOptions: null,
        new PageMargins(0.5, 0.5, 0.5, 0.5, 0.3, 0.3),
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: []);

    private static (LayoutResult Result, CompatibilityReport Report) Layout(Sheet sheet)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            TestSheets.Styles([TestSheets.Xf()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64))).Layout(Workbook(sheet), LayoutEngineRun.Options, builder);
        return (result, LayoutReport.Seal(builder));
    }
}
