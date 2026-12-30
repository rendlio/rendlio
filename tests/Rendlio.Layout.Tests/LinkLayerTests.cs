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
        cell.X.ShouldBe(36.0 + LayoutConstants.BlockInsetPt, 1e-9);
        cell.Y.ShouldBe(36.0 + LayoutConstants.BlockInsetPt, 1e-9);
        links[1].Rect.X.ShouldBe(cell.X + cell.W, 1e-9);
        links[1].Rect.Y.ShouldBe(cell.Y + cell.H, 1e-9);
        links[1].Rect.H.ShouldBe(cell.H, 1e-9);
        (links[1].Rect.X + links[1].Rect.W).ShouldBe(text.XPt + text.Glyphs.Sum(static glyph => glyph.AdvPt), 1e-9);
        links[1].Rect.W.ShouldBeGreaterThan(cell.W);
    }

    [Fact]
    public void A_hyperlink_of_a_cell_goes_before_the_formula_in_it()
    {
        Sheet sheet = Formula("HYPERLINK(\"https://shop.example/formula\",\"open\")", shown: "open") with
        {
            Hyperlinks = [Link("A1", "hyperlink")],
        };

        Uris(Layout(sheet).Result).ShouldBe([Shop + "hyperlink"]);
    }

    [Fact]
    public void Of_two_links_of_a_cell_the_later_counts_also_when_it_is_left_out()
    {
        Sheet sheet = TestSheets.Of(rows: [TestSheets.PlainRow(1, TestSheets.Text("A1", "x"), TestSheets.Text("B1", "x"))]) with
        {
            Hyperlinks =
            [
                Link("A1", "earlier"),
                new Hyperlink(TestSheets.Range("A1", "A1"), "ftp://shop.example/later", null, null),
                new Hyperlink(TestSheets.Range("B1", "B1"), "ftp://shop.example/earlier", null, null),
                Link("B1", "later"),
            ],
        };

        Uris(Layout(sheet).Result).ShouldBe([Shop + "later"]);
    }

    [Fact]
    public void A_name_of_the_sheet_itself_goes_before_one_of_the_workbook()
    {
        Sheet here = TestSheets.Of(name: "Here", index: 0);
        Sheet other = TestSheets.Of(name: "Other", index: 1);
        LinkTargets targets = new([here, other], [Name("Spot", null, "Here", "A1"), Name("Spot", 1, "Other", "B2")]);
        var link = new Hyperlink(TestSheets.Range("A1", "A1"), null, "spot", null);

        targets.Of(other, link).ShouldBe(new LinkTarget(LinkVerdict.Place, Sheet: other, Cell: TestSheets.Ref("B2")));
        targets.Of(here, link).ShouldBe(new LinkTarget(LinkVerdict.Place, Sheet: here, Cell: TestSheets.Ref("A1")));
    }

    [Fact]
    public void A_jump_leads_to_where_its_cell_stands_under_repeated_titles_and_at_another_size()
    {
        // Rows of 30 pt at half the size, so that C55 is on the second page. It has a link of its own, whose
        // area says where the cell stands.
        Sheet sheet = TestSheets.Of(
            rows: [.. Enumerable.Range(1, 60).Select(static row => TestSheets.RowOfHeight(row, 30.0, TestSheets.Text("A" + row, "x"), TestSheets.Text("C" + row, "x")))],
            columns: [TestSheets.ColumnsOfWidth(1, 3, 20.0)]) with
        {
            Hyperlinks = [new Hyperlink(TestSheets.Range("A2", "A2"), null, "C55", null), Link("C55", "here"), Link("A1", "title")],
            Print = Scaled(50),
        };
        var titles = new DefinedName(
            DefinedName.PrintTitles,
            0,
            "Sheet1!$1:$1",
            [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)))]);

        IReadOnlyList<IrPage> pages = Layout(sheet, titles).Result.Ir.Pages;

        pages.Count.ShouldBe(2);
        pages[1].Links!.ShouldContain(static link => link.Uri == Shop + "title", "the title is repeated on the second page");
        IrRect cell = pages[1].Links!.Single(static link => link.Uri == Shop + "here").Rect;
        IrDestination target = pages[0].Links!.Single(static link => link.Target is not null).Target!;
        target.Page.ShouldBe(1);
        target.XPt.ShouldBe(cell.X, 1e-9);
        target.YPt.ShouldBe(cell.Y, 1e-9);
    }

    [Theory]

    // The cell shows nothing, and what it could have shown takes calculating.
    [InlineData("IF(B2=\"\",\"\",HYPERLINK(C2,UPPER(B2)))", "")]

    // The cell shows the lookup and not the call, and the lookup only has the word in the name of its sheet.
    [InlineData("IF(B2=\"\",HYPERLINK(\"https://shop.example/add\",\"add\"),Hyperlinks!A1)", "found")]
    public void A_cell_that_shows_something_else_than_its_link_is_none_and_nothing_to_report(string formula, string shown)
    {
        (LayoutResult result, CompatibilityReport report) = Layout(Formula(formula, shown));

        Uris(result).ShouldBeEmpty();
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_PARSE_Hyperlinks);
    }

    [Theory]

    // What the file has for =HYPERLINK([@URL]) in a table: the comma belongs to the reference.
    [InlineData("HYPERLINK(Table1[[#This Row],[URL]])", Shop + "table")]
    [InlineData("IF(Table1[a']b,c]=1,HYPERLINK(\"https://shop.example/table\",\"open\"),\"no\")", "open")]
    public void A_comma_in_square_brackets_separates_no_arguments(string formula, string shown) =>
        Uris(Layout(Formula(formula, shown)).Result).ShouldBe([Shop + "table"]);

    [Theory]
    [InlineData(999_999_999_999_999.0, "999999999999999")]
    [InlineData(-5.0, "-5")]
    [InlineData(0.0, "0")]

    // A longer one and one with decimals are not only read (FS-03 §15.1), so the report names their cells.
    [InlineData(1_000_000_000_000_000.0, null)]
    [InlineData(-1.5, null)]
    public void A_whole_number_of_up_to_15_digits_is_written_into_an_address(double number, string? written)
    {
        Sheet sheet = TestSheets.Of(rows: [TestSheets.PlainRow(1, TestSheets.Number("B1", number))]);
        var cell = new CellRef(1, 1);

        new LinkTargets([sheet], []).Of(sheet, new LinkFormula(cell, "HYPERLINK(\"https://shop.example/\"&B1,\"open\")", cell))
            .ShouldBe(written is null ? new LinkTarget(LinkVerdict.Unknown) : new LinkTarget(LinkVerdict.Address, Shop + written));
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

    /// <summary>A sheet whose first cell has a formula with this result.</summary>
    private static Sheet Formula(string formula, string shown) =>
        TestSheets.Of(rows: [TestSheets.PlainRow(1, TestSheets.Text("A1", shown), TestSheets.Text("D1", "x"))]) with
        {
            LinkFormulas = [new LinkFormula(new CellRef(1, 1), formula, new CellRef(1, 1))],
        };

    private static DefinedName Name(string name, int? sheet, string on, string cell) =>
        new(name, sheet, on + "!" + cell, [new NameArea(on, NameAreaKind.Rectangle, TestSheets.Range(cell, cell))]);

    private static IEnumerable<string?> Uris(LayoutResult result) =>
        result.Ir.Pages.SelectMany(static page => page.Links ?? []).Select(static link => link.Uri);

    private static WorkbookModel Workbook(Sheet sheet, params DefinedName[] names) =>
        new(DateSystem.Date1900, [sheet], names, DocProps: null, WorkbookDetections.None);

    private static PrintSettings Scaled(int percent) => new(
        FitToPage: null,
        new PageSetup(9, null, null, null, percent, null, null, null, null, null, null, null, null, null),
        PrintOptions: null,
        new PageMargins(0.5, 0.5, 0.5, 0.5, 0.3, 0.3),
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: []);

    private static (LayoutResult Result, CompatibilityReport Report) Layout(Sheet sheet, params DefinedName[] names)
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
            new string('0', 64))).Layout(Workbook(sheet, names), LayoutEngineRun.Options, builder);
        return (result, LayoutReport.Seal(builder));
    }
}
