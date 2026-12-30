using System.Globalization;
using System.Security;
using System.Text;
using Rendlio.Harness;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/links</c> — FS-03 §15: which links of a workbook can be clicked in the document, what
/// they lead to, and where on the page they lie.
/// </summary>
/// <remarks>
/// The tables say what this program does. What Excel 16.0.20625 does with the same workbook is in the
/// fixture's README. The workbook is written from the tables, only when <c>RENDLIO_WRITE_FIXTURES=1</c>.
/// </remarks>
public sealed class LinksFixtureTests
{
    private const string Fixture = "LAY/links";

    // What a link comes to when it is no address.
    private const string Refused = "refused";
    private const string Nowhere = "nowhere";
    private const string Unknown = "unknown";
    private const string Silent = "silent";
    private const string Jump = "jump";

    private const string Shop = "https://shop.example/";

    /// <summary>Sheet <c>Addresses</c>, one hyperlink a row: its target, its <c>@location</c>, what comes of it.</summary>
    private static readonly (string? Target, string? Location, string Becomes)[] Addresses =
    [
        (Shop + "offer?no=12&lang=de#top", null, Shop + "offer?no=12&lang=de#top"),
        ("HTTP://Shop.example", null, "HTTP://Shop.example"),
        ("mailto:sales@shop.example?subject=Offer 12", null, "mailto:sales@shop.example?subject=Offer%2012"),

        // Characters an address may not hold, and those that are written the long way already.
        (Shop + "with space", null, Shop + "with%20space"),
        (Shop + "\u00FCbersicht?q=\u00E4", null, Shop + "%C3%BCbersicht?q=%C3%A4"),
        (Shop + "100%", null, Shop + "100%25"),
        (Shop + "a%20b", null, Shop + "a%20b"),
        (Shop + "(one)|<two>", null, Shop + "(one)%7C%3Ctwo%3E"),
        ("http:\\\\shop.example\\a?b=\\", null, "http://shop.example/a?b=%5C"),

        // White space round an address is none of it; Excel's own files have a no-break space there.
        (" " + Shop + "lead", null, Shop + "lead"),
        ("mailto:sales@shop.example\u00A0", null, "mailto:sales@shop.example"),

        // Excel keeps what stands behind the number sign apart.
        (Shop + "terms", "delivery", Shop + "terms#delivery"),
        (Shop + "terms#old", "new", Shop + "terms#new"),
        ("http://shop.example/", "!/news", "http://shop.example/#!/news"),

        // Neither a web nor a mail address.
        ("ftp://shop.example/list", null, Refused),
        ("file:///C:/lists/prices.xlsx", null, Refused),
        ("prices.xlsx", null, Refused),
        ("prices.xlsx", "Sheet1!A1", Refused),
        ("//server/share/prices.xlsx", null, Refused),
        ("www.shop.example", null, Refused),
        ("javascript:alert(1)", null, Refused),
        ("JavaScript:location='https://shop.example/'", null, Refused),
        ("data:text/html,x", null, Refused),
        ("httpx://shop.example/", null, Refused),

        // No target in it.
        ("https://", null, Nowhere),
        ("mailto:", null, Nowhere),
        (null, null, Nowhere),
    ];

    /// <summary>Sheet <c>Formulas</c>, one a row: the formula, what the cell shows, what comes of it.</summary>
    private static readonly (string Formula, string Shown, string Becomes)[] Formulas =
    [
        ("HYPERLINK(\"https://shop.example/one\")", Shop + "one", Shop + "one"),
        ("HYPERLINK(\"https://shop.example/two\",\"friendly\")", "friendly", Shop + "two"),
        ("hyperlink( \"https://shop.example/a \"\"b\"\"\" , 42 )", "42", Shop + "a%20%22b%22"),
        ("HYPERLINK(C1,\"by cell\")", "by cell", Shop + "cell"),
        ("HYPERLINK('Anna''s list'!$B$2,\"by cell of another sheet\")", "by cell of another sheet", Shop + "anna"),
        ("HYPERLINK(\"https://shop.example/\"&C2&\"/\"&C3,\"joined\")", "joined", Shop + "word/4006381333931"),
        ("HYPERLINK(CONCATENATE(\"https://shop.example/\",C2,\"?no=\",$C3&\"\"),\"joined\")", "joined", Shop + "word?no=4006381333931"),
        ("HYPERLINK(\"https://shop.example/\"&C9,\"an empty cell\")", "an empty cell", Shop),
        ("HYPERLINK(\"mailto:sales@shop.example?subject=\"&C2,\"mail\")", "mail", "mailto:sales@shop.example?subject=word"),
        ("HYPERLINK(\"#Long!B60\",\"a place\")", "a place", Jump),
        ("HYPERLINK(\"#C2\",\"a place on this sheet\")", "a place on this sheet", Jump),
        ("HYPERLINK(\"#Chapter\",\"a name\")", "a name", Jump),

        // With one argument the cell shows the address, however it was worked out.
        ("HYPERLINK(\"https://shop.example/\"&TEXT(C3,\"0\"))", Shop + "4006381333931", Shop + "4006381333931"),

        // Of two values the cell shows one, so the other was not taken.
        ("IF(C2=\"word\",HYPERLINK(\"https://shop.example/if\",\"yes\"),\"no\")", "yes", Shop + "if"),
        ("IF(C2=\"\",\"\",HYPERLINK(\"https://shop.example/\"&C2,\"open\"))", "open", Shop + "word"),
        ("IFERROR(HYPERLINK(\"https://shop.example/iferror\",C2),\"\")", "word", Shop + "iferror"),
        ("IF(C2=\"word\",\"no\",HYPERLINK(\"https://shop.example/if\",\"yes\"))", "no", Silent),
        ("IF(C2=\"word\",\"\",HYPERLINK(\"https://shop.example/if\",\"yes\"))", "", Silent),
        ("IF(C2=\"word\",HYPERLINK(\"https://shop.example/if\",\"same\"),\"same\")", "same", Unknown),

        // An address that takes calculating.
        ("HYPERLINK(\"https://shop.example/\"&TEXT(C3,\"0\"),\"calculated\")", "calculated", Unknown),
        ("HYPERLINK(\"https://shop.example/\"&C4,\"decimals\")", "decimals", Unknown),
        ("HYPERLINK(\"https://shop.example/\",\"a\")&HYPERLINK(\"https://shop.example/\",\"b\")", "ab", Unknown),

        // Excel takes this one for a file beside the workbook.
        ("HYPERLINK(\"Long!B60\",\"no number sign\")", "no number sign", Refused),
        ("HYPERLINK(\"javascript:alert(1)\",\"script\")", "script", Refused),
        ("HYPERLINK(\"#Missing!A1\",\"no such place\")", "no such place", Nowhere),
    ];

    /// <summary>The cells in column C of <c>Formulas</c>.</summary>
    private static readonly string[] FormulaCells = [Shop + "cell", "word", "4006381333931", "1.25"];

    /// <summary>Sheet <c>Places</c>, one a row: the <c>@location</c>, and the cell it leads to, if any is printed.</summary>
    private static readonly (string Location, string? Sheet, string Cell)[] Places =
    [
        ("Long!A1", "Long", "A1"),
        ("Long!B60", "Long", "B60"),
        ("'long'!$B$60:$C$70", "Long", "B60"),
        ("Long!C62,Long!A1", "Long", "C62"),
        ("Chapter", "Long", "B5"),
        ("A3", "Places", "A3"),
        ("'Anna''s list'!C4", "Anna's list", "C4"),

        // On a sheet that prints from B2 on, A1 is the sheet.
        ("'Anna''s list'!A1", "Anna's list", "B2"),

        ("Secret!A1", null, ""),
        ("Missing!A1", null, ""),
        ("Missing", null, ""),
        ("Rate", null, ""),
    ];

    /// <summary>
    /// Sheet <c>Areas</c>: which cells a link is for, and which cells its areas cover, by page of the sheet.
    /// Row 1 and column A are repeated, and page 2 begins with row 12.
    /// </summary>
    private static readonly (string Range, string Name, (int Page, string From, string To)[] Covers)[] Areas =
    [
        ("A1", "title", [(0, "A1", "A1"), (1, "A1", "A1")]),
        ("B2", "cell", [(0, "B2", "B2")]),
        ("B3", "empty", [(0, "B3", "B3")]),

        // The first cell of a merged range stands for all of it, and so does the whole range.
        ("B4", "merged", [(0, "B4", "C4")]),
        ("B5:C6", "mergedtoo", [(0, "B5", "C6")]),
        ("B7:C8", "range", [(0, "B7", "C8")]),
        ("B9", "hidden", []),

        // Over the end of the page, and on the next one under the title.
        ("B11:B12", "across", [(0, "B11", "B11"), (1, "B12", "B12")]),

        // Of two links of one cell the later one counts.
        ("B13", "first", []),
        ("B13", "second", [(1, "B13", "B13")]),
        ("AA900", "outside", []),
    ];

    [Fact]
    public void Rewrites_the_workbook_only_when_asked()
    {
        string path = RepoPaths.FixtureFile(Fixture, "input.xlsx");
        if (string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(RepoPaths.Fixture(Fixture));
            File.WriteAllBytes(path, Workbook());
        }

        File.ReadAllBytes(path).ShouldBe(Workbook(), "the committed bytes are the generator's");
    }

    [Fact]
    public void Only_web_and_mail_addresses_are_written_and_in_characters_a_PDF_may_hold()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        Row(run, "Addresses", Addresses.Length).ShouldBe([.. Addresses.Select(static link => Visible(link.Becomes))]);

        Counted(run, Features.F_SEC_HyperlinkScheme, FeatureStatus.Skipped, "Addresses")
            .ShouldBe(Rows([.. Addresses.Select(static link => link.Becomes)], Refused));
        Counted(run, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped, "Addresses")
            .ShouldBe(Rows([.. Addresses.Select(static link => link.Becomes)], Nowhere));
    }

    [Fact]
    public void A_HYPERLINK_formula_makes_the_same_link()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        string[] becomes = [.. Formulas.Select(static link => link.Becomes)];

        Row(run, "Formulas", Formulas.Length).ShouldBe([.. becomes.Select(Visible)]);

        Counted(run, Features.F_PARSE_Hyperlinks, FeatureStatus.Approximated, "Formulas").ShouldBe(Rows(becomes, Unknown));
        Counted(run, Features.F_SEC_HyperlinkScheme, FeatureStatus.Skipped, "Formulas").ShouldBe(Rows(becomes, Refused));
        Counted(run, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped, "Formulas").ShouldBe(Rows(becomes, Nowhere));
    }

    [Fact]
    public void A_formula_that_was_filled_down_takes_each_row_its_own_cells()
    {
        // The file has the text once, for D1; its relative references move with the cell.
        OnSheet(LayoutEngineRun.Layout(Fixture), "Formulas")
            .Where(static link => link.Link.Rect.X >= Cell("Formulas", "D1").Area.X)
            .Select(static link => link.Link.Uri)
            .ShouldBe([Shop + "word/word", Shop + "4006381333931/word"]);
    }

    [Fact]
    public void A_place_in_the_workbook_is_a_jump_if_it_is_printed()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IrLink[] links = [.. OnSheet(run, "Places").Select(static link => link.Link)];
        string[] printed = [.. Places.Where(static place => place.Sheet is not null).Select(static place => place.Location)];
        links.Length.ShouldBe(printed.Length);

        int at = 0;
        foreach ((string location, string? sheet, string cell) in Places)
        {
            if (sheet is null)
            {
                continue;
            }

            // The first row and the first column of a page count from the edge of the paper.
            (int page, IrRect area, bool top, bool left) = Cell(sheet, cell);
            IrDestination target = links[at++].Target.ShouldNotBeNull(location);
            target.Page.ShouldBe(FirstPage(run, sheet) + page, location);
            target.XPt.ShouldBe(left ? 0.0 : area.X, 1e-9, location);
            target.YPt.ShouldBe(top ? 0.0 : area.Y, 1e-9, location);
        }

        Cell("Long", "B60").Page.ShouldBe(1, "the fixture has a jump to a second page");
        Counted(run, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped, "Places").ShouldBe([9, 10, 11, 12]);
    }

    [Fact]
    public void An_area_covers_its_cells_on_every_page_that_shows_them()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        ILookup<string?, (int Page, IrLink Link)> links = OnSheet(run, "Areas").ToLookup(static link => link.Link.Uri);

        foreach ((string range, string name, (int Page, string From, string To)[] covers) in Areas)
        {
            (int Page, IrRect Area)[] found = [.. links[Shop + name].Select(static link => (link.Page, link.Link.Rect))];
            found.Length.ShouldBe(covers.Length, range);
            for (int at = 0; at < covers.Length; at++)
            {
                IrRect from = Cell("Areas", covers[at].From, covers[at].Page).Area;
                IrRect to = Cell("Areas", covers[at].To, covers[at].Page).Area;
                found[at].Page.ShouldBe(covers[at].Page, range);
                Edges(found[at].Area).ShouldBe((Edges(from).Left, Edges(from).Top, Edges(to).Right, Edges(to).Bottom), range);
            }
        }
    }

    [Fact]
    public void An_area_reaches_as_far_as_the_text_of_its_cell()
    {
        // B14 runs over into C14 and ends there; B15 is cut off at once by C15; D16 is set to the right
        // and runs over to the left.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IrRect Area(string name) => OnSheet(run, "Areas").Single(link => link.Link.Uri == Shop + name).Link.Rect;

        (double left, _, double right, _) = Edges(Area("textright"));
        left.ShouldBe(Edges(Cell("Areas", "B14", 1).Area).Left);
        right.ShouldBeGreaterThan(Edges(Cell("Areas", "B14", 1).Area).Right);
        right.ShouldBeLessThan(Edges(Cell("Areas", "C14", 1).Area).Right);

        Edges(Area("textcut")).ShouldBe(Edges(Cell("Areas", "B15", 1).Area));

        (left, _, right, _) = Edges(Area("textleft"));
        right.ShouldBe(Edges(Cell("Areas", "D16", 1).Area).Right);
        left.ShouldBeLessThan(Cell("Areas", "D16", 1).Area.X);
        left.ShouldBeGreaterThan(Cell("Areas", "B16", 1).Area.X);
    }

    [Fact]
    public void The_document_is_valid_and_reads_back_the_same()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Result.Ir.IrVersion.ShouldBe(IrJson.IrVersionWithLinks);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty();
        IrJson.WriteUtf8(IrJson.ReadUtf8(run.Canonical)).ShouldBe(run.Canonical);
    }

    [Fact]
    public void A_run_that_makes_pictures_has_no_links_and_says_nothing_about_them()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options with { Links = false });

        run.Result.Ir.IrVersion.ShouldBe(IrJson.IrVersion);
        run.Mentions(Features.F_PARSE_Hyperlinks).ShouldBeFalse();
        run.Mentions(Features.F_SEC_HyperlinkScheme).ShouldBeFalse();
    }

    [Fact]
    public void A_diagnose_says_the_same_as_a_conversion_but_for_what_only_the_pages_tell()
    {
        WorkbookModel workbook = LayoutFixtureRun.Read(Fixture).Workbook;
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        foreach (Sheet sheet in workbook.Sheets)
        {
            LinkLayer.Classify(sheet, workbook, report);
        }

        IReadOnlyList<FeatureEntry> diagnosed = LayoutReport.Seal(report).Features;
        LayoutEngineRunResult converted = LayoutEngineRun.Layout(Fixture);

        Count(diagnosed, Features.F_SEC_HyperlinkScheme, FeatureStatus.Skipped)
            .ShouldBe(Count(converted.Features, Features.F_SEC_HyperlinkScheme, FeatureStatus.Skipped));
        Count(diagnosed, Features.F_PARSE_Hyperlinks, FeatureStatus.Approximated)
            .ShouldBe(Count(converted.Features, Features.F_PARSE_Hyperlinks, FeatureStatus.Approximated));

        // Secret is a sheet of the workbook, and only a conversion knows that it is not printed.
        Count(diagnosed, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped)
            .ShouldBe(Count(converted.Features, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped) - 1);

        static int Count(IReadOnlyList<FeatureEntry> features, string id, FeatureStatus status) =>
            features.Single(entry => entry.Id == id && entry.Status == status).Count;
    }

    private static string? Visible(string becomes) =>
        becomes is Refused or Nowhere or Unknown or Silent ? null : becomes;

    /// <summary>What the links in column A of a sheet of one page lead to, row by row.</summary>
    private static string?[] Row(LayoutEngineRunResult run, string sheet, int rows)
    {
        (_, _, SheetPages pages) = Paginated(sheet);
        string?[] found = new string?[rows];
        foreach ((_, IrLink link) in OnSheet(run, sheet))
        {
            IrRect area = link.Rect;
            for (int row = 1; row <= rows; row++)
            {
                if (Edges(On(pages, new CellRef(row, 1), 0)!.Value.Area) is var cell && Edges(area) is var edges
                    && edges.Left == cell.Left && edges.Top == cell.Top)
                {
                    found[row - 1] = link.Uri ?? Jump;
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Where a cell is printed, added up from the widths and heights of the grid: its page of the sheet, the
    /// place on it, and whether it is in the first row or the first column there.
    /// </summary>
    private static (int Page, IrRect Area, bool Top, bool Left) Cell(string sheet, string cell, int? onPage = null)
    {
        SheetPages pages = Paginated(sheet).Pages;
        for (int page = onPage ?? 0; page < pages.PageCount; page++)
        {
            if (On(pages, TestSheets.Ref(cell), page) is { } found)
            {
                return found;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(cell), cell, "This cell is not printed.");
    }

    private static (int Page, IrRect Area, bool Top, bool Left)? On(SheetPages pages, CellRef cell, int page)
    {
        AreaPages area = pages.Areas.ShouldHaveSingleItem();
        PagePlacement placement = area.Pages[page];
        PageSlice slice = placement.Slice;
        int[] columns = [.. slice.TitleCols ? [1] : Array.Empty<int>(), .. Enumerable.Range(slice.C1, slice.C2 - slice.C1 + 1)];
        int[] rows = [.. slice.TitleRows ? [1] : Array.Empty<int>(), .. Enumerable.Range(slice.R1, slice.R2 - slice.R1 + 1)];
        if (!columns.Contains(cell.Col1) || !rows.Contains(cell.Row1))
        {
            return null;
        }

        double Width(int column) => placement.ScaleFactor * area.Grid.Cols.Single(one => one.Index == column).WidthPt;
        double Height(int row) => placement.ScaleFactor * area.Grid.Rows.Single(one => one.Index == row).HeightPt;
        return (
            page,
            new IrRect(
                placement.OriginXPt + columns.TakeWhile(column => column != cell.Col1).Sum(Width),
                placement.OriginYPt + rows.TakeWhile(row => row != cell.Row1).Sum(Height),
                Width(cell.Col1),
                Height(cell.Row1)),
            cell.Row1 == slice.R1,
            cell.Col1 == slice.C1);
    }

    private static (LayoutFixtureRunResult Parse, string Sheet, SheetPages Pages) Paginated(string sheet)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);
        return (parse, sheet, LayoutEngineRun.Paginate(parse, sheet));
    }

    private static (double Left, double Top, double Right, double Bottom) Edges(IrRect rect) => (
        Math.Round(rect.X, 6),
        Math.Round(rect.Y, 6),
        Math.Round(rect.X + rect.W, 6),
        Math.Round(rect.Y + rect.H, 6));

    private static int[] Rows(string[] becomes, string what) =>
        [.. Enumerable.Range(1, becomes.Length).Where(row => becomes[row - 1] == what)];

    /// <summary>The rows an entry of the report names on a sheet.</summary>
    private static int[] Counted(LayoutEngineRunResult run, string id, FeatureStatus status, string sheet)
    {
        FeatureEntry entry = run.Feature(id, status);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();
        entry.LocationsTruncated.ShouldBeFalse();
        return
        [
            .. entry.Locations
                .Where(location => location.Sheet == sheet)
                .Select(static location => int.Parse(location.Ref![1..], CultureInfo.InvariantCulture))
                .Order(),
        ];
    }

    private static int FirstPage(LayoutEngineRunResult run, string sheet) =>
        run.Result.PageMaps.TakeWhile(map => map.SheetName != sheet).Sum(static map => map.PageCount);

    /// <summary>The links of a sheet, each with the page of the sheet it is on.</summary>
    private static IEnumerable<(int Page, IrLink Link)> OnSheet(LayoutEngineRunResult run, string sheet)
    {
        int first = FirstPage(run, sheet);
        for (int page = 0; page < run.Map(sheet).PageCount; page++)
        {
            foreach (IrLink link in run.Result.Ir.Pages[first + page].Links ?? [])
            {
                yield return (page, link);
            }
        }
    }

    private static byte[] Workbook()
    {
        const string Head = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package = "http://schemas.openxmlformats.org/package/2006/";
        const string Spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        const string Long = "A long text that is linked and runs over";

        (string Name, string State, string Body, string Rels)[] sheets =
        [
            Linked("Addresses", Addresses.Length, row => Addresses[row].Target, row => Addresses[row].Location),
            Calculated(),
            Placed(),
            Linked("Places", Places.Length, static _ => null, row => Places[row].Location),
            ("Long", string.Empty, Filled(80, "A"), string.Empty),
            ("Anna's list", string.Empty, $"""<sheetData><row r="2">{Text("B2", Shop + "anna")}</row><row r="4">{Text("C4", "x")}</row></sheetData>""", string.Empty),
            ("Secret", " state=\"hidden\"", $"""<sheetData><row r="1">{Text("A1", "x")}</row></sheetData>""", string.Empty),
        ];

        var types = new StringBuilder();
        var names = new StringBuilder();
        var relationships = new StringBuilder();
        List<ZipEntrySpec> parts = [];
        for (int index = 0; index < sheets.Length; index++)
        {
            (string name, string state, string body, string rels) = sheets[index];
            types.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/worksheets/sheet{index + 1}.xml" ContentType="{Spreadsheet}worksheet+xml"/>""");
            names.Append(CultureInfo.InvariantCulture, $"""<sheet name="{SecurityElement.Escape(name)}" sheetId="{index + 1}"{state} r:id="rId{index + 1}"/>""");
            relationships.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{index + 1}" Type="{Office}/worksheet" Target="worksheets/sheet{index + 1}.xml"/>""");
            parts.Add(ZipEntrySpec.Text(
                string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{index + 1}.xml"),
                $"""{Head}<worksheet xmlns="{Main}" xmlns:r="{Office}"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/><cols><col min="1" max="30" width="20" customWidth="1"/></cols>{body}<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="9"/>{(name == "Areas" ? """<rowBreaks count="1" manualBreakCount="1"><brk id="11" max="16383" man="1"/></rowBreaks>""" : string.Empty)}</worksheet>"""));
            if (rels.Length > 0)
            {
                parts.Add(ZipEntrySpec.Text(
                    string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/_rels/sheet{index + 1}.xml.rels"),
                    $"""{Head}<Relationships xmlns="{Package}relationships">{rels}</Relationships>"""));
            }
        }

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", $"""{Head}<Types xmlns="{Package}content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{Spreadsheet}sheet.main+xml"/>{types}<Override PartName="/xl/styles.xml" ContentType="{Spreadsheet}styles+xml"/></Types>"""),
            ZipEntrySpec.Text("_rels/.rels", $"""{Head}<Relationships xmlns="{Package}relationships"><Relationship Id="rId1" Type="{Office}/officeDocument" Target="xl/workbook.xml"/></Relationships>"""),
            ZipEntrySpec.Text("xl/workbook.xml", $"""{Head}<workbook xmlns="{Main}" xmlns:r="{Office}"><sheets>{names}</sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="5">'Anna''s list'!$B$2:$C$10</definedName><definedName name="_xlnm.Print_Titles" localSheetId="2">Areas!$A:$A,Areas!$1:$1</definedName><definedName name="Chapter">Long!$B$5</definedName><definedName name="Rate">0.19</definedName></definedNames></workbook>"""),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", $"""{Head}<Relationships xmlns="{Package}relationships">{relationships}<Relationship Id="rId{sheets.Length + 1}" Type="{Office}/styles" Target="styles.xml"/></Relationships>"""),
            .. parts,
            ZipEntrySpec.Text("xl/styles.xml", $"""{Head}<styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="right"/></xf></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>"""),
        ]);

        static string Text(string cell, string text, int style = 0) =>
            $"""<c r="{cell}" s="{style}" t="inlineStr"><is><t>{SecurityElement.Escape(text)}</t></is></c>""";

        static string Filled(int rows, string column) => "<sheetData>" + string.Concat(Enumerable.Range(1, rows).Select(row =>
            string.Create(CultureInfo.InvariantCulture, $"""<row r="{row}">{Text(column + row.ToString(CultureInfo.InvariantCulture), "row")}{(row is 60 or 62 ? Text("C" + row.ToString(CultureInfo.InvariantCulture), "x") : string.Empty)}</row>"""))) + "</sheetData>";

        // One hyperlink in column A of every row.
        static (string Name, string State, string Body, string Rels) Linked(
            string name,
            int rows,
            Func<int, string?> target,
            Func<int, string?> location)
        {
            var links = new StringBuilder();
            var rels = new StringBuilder();
            for (int row = 0; row < rows; row++)
            {
                links.Append(CultureInfo.InvariantCulture, $"""<hyperlink ref="A{row + 1}" """);
                if (target(row) is { } uri)
                {
                    links.Append(CultureInfo.InvariantCulture, $"""r:id="rId{row + 1}" """);
                    rels.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{row + 1}" Type="{Office}/hyperlink" Target="{SecurityElement.Escape(uri)}" TargetMode="External"/>""");
                }

                if (location(row) is { } place)
                {
                    links.Append(CultureInfo.InvariantCulture, $"""location="{SecurityElement.Escape(place)}" """);
                }

                links.Append("/>");
            }

            return (name, string.Empty, Filled(rows, "A") + "<hyperlinks>" + links + "</hyperlinks>", rels.ToString());
        }

        static (string Name, string State, string Body, string Rels) Calculated()
        {
            var rows = new StringBuilder();
            for (int row = 0; row < Formulas.Length; row++)
            {
                (string formula, string shown, _) = Formulas[row];
                string extra = row < FormulaCells.Length
                    ? row < 2
                        ? Text("C" + (row + 1).ToString(CultureInfo.InvariantCulture), FormulaCells[row])
                        : string.Create(CultureInfo.InvariantCulture, $"""<c r="C{row + 1}"><v>{FormulaCells[row]}</v></c>""")
                    : string.Empty;

                // D1 filled down to D2: the text is there once.
                string filled = row switch
                {
                    0 => $"""<c r="D1" t="str"><f t="shared" ref="D1:D2" si="0">HYPERLINK("{Shop}"&amp;C2&amp;"/"&amp;C$2,"filled down")</f><v>filled down</v></c>""",
                    1 => """<c r="D2" t="str"><f t="shared" si="0"/><v>filled down</v></c>""",
                    _ => string.Empty,
                };
                rows.Append(CultureInfo.InvariantCulture, $"""<row r="{row + 1}"><c r="A{row + 1}" t="str"><f>{SecurityElement.Escape(formula)}</f><v>{SecurityElement.Escape(shown)}</v></c>{extra}{filled}</row>""");
            }

            return ("Formulas", string.Empty, $"<sheetData>{rows}</sheetData>", string.Empty);
        }

        static (string Name, string State, string Body, string Rels) Placed()
        {
            (string Range, string Name)[] all =
            [
                .. Areas.Select(static area => (area.Range, area.Name)),
                ("B14", "textright"),
                ("B15", "textcut"),
                ("D16", "textleft"),
            ];
            var rows = new StringBuilder();
            for (int row = 1; row <= 16; row++)
            {
                string cells = row switch
                {
                    3 => """<c r="B3"/>""",
                    14 => Text("B14", Long + " and over") + Text("D14", "x"),
                    15 => Text("B15", Long) + Text("C15", "x"),
                    16 => Text("D16", Long, style: 1),
                    _ => Text("B" + row.ToString(CultureInfo.InvariantCulture), "x"),
                };
                string title = row == 1 ? Text("A1", "title") : string.Empty;
                rows.Append(CultureInfo.InvariantCulture, $"""<row r="{row}" ht="30" customHeight="1"{(row == 9 ? " hidden=\"1\"" : string.Empty)}>{title}{cells}</row>""");
            }

            var links = new StringBuilder();
            var rels = new StringBuilder();
            for (int at = 0; at < all.Length; at++)
            {
                links.Append(CultureInfo.InvariantCulture, $"""<hyperlink ref="{all[at].Range}" r:id="rId{at + 1}"/>""");
                rels.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{at + 1}" Type="{Office}/hyperlink" Target="{Shop}{all[at].Name}" TargetMode="External"/>""");
            }

            return ("Areas", string.Empty, $"""<sheetData>{rows}</sheetData><mergeCells count="2"><mergeCell ref="B4:C4"/><mergeCell ref="B5:C6"/></mergeCells><hyperlinks>{links}</hyperlinks>""", rels.ToString());
        }
    }
}
