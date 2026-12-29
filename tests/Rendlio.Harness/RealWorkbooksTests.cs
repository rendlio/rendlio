using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Harness.RealWorkbooks;
using Group = Rendlio.Harness.RealWorkbooks.Group;

namespace Rendlio.Harness;

/// <summary>The comparison of real workbooks with Excel: what is chosen, what is said, and what is kept silent.</summary>
public sealed partial class RealWorkbooksTests
{
    private const string Names = "<workbook xmlns:r=\"r\"><sheets><sheet name=\"A\" r:id=\"rId1\"/><sheet name=\"B\" r:id=\"rId2\"/><sheet name=\"C\" r:id=\"rId3\"/></sheets></workbook>";

    private const string Relations = "<Relationships><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Target=\"/xl/worksheets/sheet2.xml\"/><Relationship Id=\"rId3\" Target=\"chartsheets/sheet2.xml\"/></Relationships>";

    [Fact]
    public void A_workbook_is_counted_in_its_filled_cells()
    {
        Census census = Count(
            "<c r=\"A1\"><v>1</v></c><c r=\"B1\" s=\"4\"/><c r=\"C1\"><f>A1+1</f><v>2</v></c><c r=\"D1\" t=\"inlineStr\"><is><t>x</t></is></c><c r=\"E1\"><v/></c>",
            "<pageSetup paperSize=\"9\" orientation=\"portrait\"/>");

        census.Cells.ShouldBe(3);
        census.Formulas.ShouldBe(1);
        census.Sheets.ShouldBe(2);
        census.StoredValues.ShouldBeFalse();
        census.LetterSheets.ShouldBe([2], "only the second sheet names no paper, and the third is a chart");
    }

    [Fact]
    public void A_formula_that_reads_the_clock_keeps_its_stored_value()
    {
        Count("<c r=\"A1\"><f>TODAY()-3</f><v>1</v></c>", string.Empty).StoredValues.ShouldBeTrue();
        Count("<c r=\"A1\" t=\"str\"><f>\"TODAY\"</f><v>TODAY</v></c>", string.Empty).StoredValues.ShouldBeFalse();
    }

    [Theory]
    [InlineData(1000, false, true)]
    [InlineData(999, false, false)]
    [InlineData(50, true, true)]
    [InlineData(49, true, false)]
    public void The_public_workbooks_are_taken_by_rule(int cells, bool drawn, bool real) =>
        new Census(cells, 0, 1, drawn ? [Census.Chart] : [], false, []).IsReal.ShouldBe(real);

    [Fact]
    public void A_page_too_few_on_one_sheet_does_not_shift_the_next()
    {
        IReadOnlyList<PagePair> pairs = PagePairs.Of(
            [new("One", true, 2), new("Hidden", false, 0), new("Two", true, 1)], 3,
            [new("One", true, 1), new("Two", true, 1), new("Three", true, 1)], 3);

        pairs.ShouldBe(
        [
            new PagePair("One", 1, 0, 0), new PagePair("One", 2, 1, null), new PagePair("Two", 1, 2, 1),
            new PagePair("Three", 1, null, 2),
        ]);
    }

    [Fact]
    public void Pages_are_paired_in_their_order_when_the_sheets_do_not_add_up() =>
        PagePairs.Of([new("One", true, 1)], 2, [new("One", true, 1)], 1)
            .ShouldBe([new PagePair(null, 1, 0, 0), new PagePair(null, 2, 1, null)]);

    [Fact]
    public void A_page_is_alike_only_with_every_word_on_it()
    {
        Page(96.0).Verdict.ShouldBe(Verdict.Alike);
        (Page(96.0) with { WordsMissing = 1 }).Verdict.ShouldBe(Verdict.Close);
        Page(69.9).Verdict.ShouldBe(Verdict.Different);
        (Page(0.0) with { Ours = null }).Verdict.ShouldBe(Verdict.Missing);
        (Page(0.0) with { Excel = null }).Verdict.ShouldBe(Verdict.Extra);
    }

    [Fact]
    public void The_same_page_is_100_an_empty_one_0_and_a_small_shift_costs_less_than_a_large_one()
    {
        RasterPage page = Raster(0);

        Likeness.Of(page, Raster(0)).ShouldBe(100.0);
        Likeness.Of(page, Raster(null)).ShouldBeLessThan(1.0);
        double near = Likeness.Of(page, Raster(1));
        double far = Likeness.Of(page, Raster(60));
        near.ShouldBeGreaterThan(far + 10.0);
        near.ShouldBeLessThan(100.0);
    }

    [Fact]
    public void The_first_difference_is_where_the_page_begins_to_go_wrong()
    {
        PageText excel = Words(("Name", 50, 60), ("Amount", 200, 60), ("Alder", 50, 80), ("12.50", 200, 80));

        Named(excel, Words(("Name", 50, 60), ("Amount", 188, 60), ("Alder", 50, 80), ("12.50", 188, 80)))
            .ShouldBe(new Difference(FirstDifference.Columns, "sheet 'S', page 1: from 'Amount' on, words stand 12 pt too far left"));
        Named(excel, Words(("Name", 50, 60), ("Amount", 200, 60), ("Alder", 50, 80), ("12.5", 200, 80)))
            .ShouldBe(new Difference(FirstDifference.Word, "sheet 'S', page 1: '12.50' reads '12.5'"));
        Named(excel, excel)
            .ShouldBe(new Difference(FirstDifference.Drawing, "sheet 'S', page 1: the words are in place; fills, lines, pictures or charts are not"));
    }

    [Fact]
    public void What_belongs_to_others_is_a_count_in_the_table()
    {
        IReadOnlyList<WorkbookResult> results = [Result("invoice", Group.Ours), Result("T-01", Group.Templates), Result("G-01", Group.Gallery), Result("P-01", Group.Private)];
        var seen = results.ToDictionary(static result => result.Id, static result => Noted(result, "secret of " + result.Id), StringComparer.Ordinal);

        PublishedTable table = Table.Of(results, seen, "2026-12-29");
        string published = Table.Markdown(table, results) + JsonSerializer.Serialize(table, Store.Json);

        table.Together.Workbooks.ShouldBe(1, "the number is made of what everybody can repeat");
        table.Groups[Group.Private].Workbooks.ShouldBe(1);
        published.ShouldContain("secret of invoice");
        published.ShouldContain("Title of invoice");
        foreach (string id in (string[])["T-01", "G-01", "P-01"])
        {
            published.ShouldNotContain(id);
        }
    }

    [Fact]
    public void Following_pages_of_one_kind_are_one_entry() =>
        Table.Runs([Page(97.0), Page(31.0) with { Page = 2 }, Page(44.0) with { Page = 3 }, Page(0.0) with { Page = 4, Ours = null }])
            .ShouldBe("page 1 alike (97.0); pages 2-3 different (31.0 to 44.0); page 4 missing");

    [Fact]
    public void A_long_document_shows_its_first_pages_and_its_worst()
    {
        PageResult[] pages = [.. Enumerable.Range(1, 40).Select(static page => Page(page == 33 ? 5.0 : 60.0 + (page / 10.0)) with { Page = page })];

        IReadOnlyList<int> shown = Comparison.Shown(pages);

        shown.Count.ShouldBe(12);
        shown.Take(3).ShouldBe([0, 1, 2]);
        shown.ShouldContain(32);
    }

    [Fact]
    public void What_somebody_saw_is_marked_once_a_page_a_word_or_the_picture_has_moved()
    {
        WorkbookResult result = Result("invoice", Group.Ours) with { WordsMissing = 966 };
        Seen seen = Noted(result, "Wrong separators");

        Table.First(result, seen).ShouldBe("Wrong separators");
        foreach (WorkbookResult moved in (WorkbookResult[])
        [
            result with { WordsMissing = 0 },
            result with { WordsExtra = 1 },
            result with { Pages = [Page(50.0), Page(50.0) with { Page = 2 }] },
            result with { Pages = [Page(53.1)] },
        ])
        {
            Table.First(moved, seen)!.ShouldEndWith("look again)");
        }
    }

    [Fact]
    public void A_run_says_what_moved_and_a_part_gives_no_total()
    {
        PublishedTable before = Published(Result("invoice", Group.Ours), Result("survey", Group.Ours));
        PublishedTable now = Published(Result("invoice", Group.Ours) with { Pages = [Page(60.0)] }, Result("survey", Group.Ours));

        Movement.Of(before, now, whole: true).ShouldBe(
        [
            "Likeness 50.0 -> 55.0 over 2 workbooks",
            "Every page alike 0 -> 0, as many pages as Excel on every sheet 2 -> 2, every number and word there 2 -> 2",
            "  Our own, made in Excel: 50.0 -> 55.0 over 2",
            "  better  invoice  50.0 -> 60.0",
        ]);
        Movement.Of(before, now, whole: false).ShouldBe(["  better  invoice  50.0 -> 60.0"]);
        Movement.Of(now, now, whole: false).ShouldBe(["None of these differs from the published table."]);
    }

    [Fact]
    public void Repaired_words_and_pages_are_a_movement_where_the_likeness_stands_still()
    {
        WorkbookResult plan = Result("loan-plan-fr", Group.Ours);
        PublishedTable before = Published(plan with { WordsMissing = 966, WordsExtra = 1664 });

        Movement.Of(before, Published(plan), whole: false)
            .ShouldBe(["  better  loan-plan-fr  50.0 -> 50.0, words missing 966 -> 0, words too many 1664 -> 0"]);
        Movement.Of(Published(plan), before, whole: false).Single().ShouldStartWith("  worse   loan-plan-fr");
        Movement.Of(
                Published(plan),
                Published(plan with { Pages = [Page(50.0), Page(50.0) with { Page = 2, Excel = null }] }),
                whole: false)
            .ShouldBe(["  worse   loan-plan-fr  50.0 -> 50.0, pages 1 -> 2 (Excel 1)"]);
    }

    [Fact]
    public void Two_means_over_different_workbooks_are_not_put_beside_each_other()
    {
        PublishedTable two = Published(Result("invoice", Group.Ours), Result("survey", Group.Ours), Result("G-01", Group.Gallery));
        PublishedTable one = Published(Result("invoice", Group.Ours));

        Movement.Of(two, one, whole: true).ShouldBe(
        [
            "No total, because these are in the published table and were not measured now: survey",
            "  Our own, made in Excel: 50.0 over 1 (the published table has 2)",
            "  Templates from Excel's own gallery: - over 0 (the published table has 1)",
            "No workbook differs from the published table.",
        ]);
        Movement.Gone(two, one).ShouldBe(["survey", "Templates from Excel's own gallery: 1 there, 0 now"]);
        Movement.Gone(one, two).ShouldBeEmpty();

        IReadOnlyList<string> more = Movement.Of(one, two, whole: true);
        more[0].ShouldBe("New, so that no number from before can be compared with: survey");
        more[1].ShouldBe("Likeness 50.0 over 2 workbooks");
    }

    [Fact]
    public void Words_are_counted_as_often_as_they_stand_there()
    {
        PageText excel = Words(("Total", 50, 60), ("12.50", 200, 60), ("12.50", 200, 80));
        PageText ours = Words(("Total", 50, 60), ("12.50", 200, 60), ("12,50", 200, 80));

        Comparison.Words([excel], [ours]).ShouldBe((1, 1));
        Comparison.Words([excel], [excel]).ShouldBe((0, 0));
        Comparison.Words([excel], []).ShouldBe((3, 0));
        Comparison.Words([excel, ours], [ours, excel]).ShouldBe((0, 0), "a word on another page is still there");
    }

    /// <summary>The headings of the data sheet are turned by 90 and by 60 degrees: 70 letters in Excel's PDF.</summary>
    [Fact]
    public void Turned_text_is_in_no_count_of_words()
    {
        byte[] pdf = File.ReadAllBytes(Path.Combine(Store.Fixtures, "technical-data-sheet", "excel.pdf"));
        IReadOnlyList<PageText> all = TextLayer.Extract(pdf).Pages;

        IReadOnlyList<PageText> upright = TurnedText.TakeOut(pdf, all, CancellationToken.None);

        (all[0].Tokens.Count - upright[0].Tokens.Count).ShouldBe(70);
        all[0].Texts.ShouldContain("H");
        upright[0].Texts.ShouldContain("GP");
    }

    [Fact]
    public void A_store_that_says_nothing_is_an_error_and_not_a_smaller_number()
    {
        string folder = Directory.CreateTempSubdirectory("real-workbooks-").FullName;
        try
        {
            var store = new Store(folder, folder);
            Should.Throw<StoreException>(store.Folders).Message.ShouldContain("groups.json");

            File.WriteAllText(Path.Combine(folder, "groups.json"), "{ \"corpus\": \"/no/such/folder\" }");
            Should.Throw<StoreException>(store.Folders).Message.ShouldContain("/no/such/folder");

            File.WriteAllText(Path.Combine(folder, "groups.json"), "{}");
            store.Folders().ShouldBe(new GroupFolders(null, null, null));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_number_stays_with_its_workbook_when_another_one_comes()
    {
        string folder = Directory.CreateTempSubdirectory("real-workbooks-").FullName;
        try
        {
            var store = new Store(folder, folder);

            store.Number("G", ["b", "c"]).ShouldBe(["G-01", "G-02"]);
            store.Number("G", ["a", "b", "c"]).ShouldBe(["G-03", "G-01", "G-02"]);
            store.Number("P", ["d"]).ShouldBe(["P-01"]);
            store.Number("G", ["c", "e"]).ShouldBe(["G-02", "G-04"], "a number that is free again is not given to another");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Each of our own workbooks has Excel's PDF of these very bytes and names nobody and no folder.</summary>
    [Fact]
    public void Our_own_workbooks_are_complete_and_carry_no_trace_of_a_computer()
    {
        string[] folders = Directory.GetDirectories(Store.Fixtures);
        folders.Length.ShouldBeGreaterThanOrEqualTo(15);

        foreach (string folder in folders)
        {
            string workbook = Path.Combine(folder, "input.xlsx");
            ExcelRecord record = Store.Read<ExcelRecord>(Path.Combine(folder, "excel.json"))!;
            record.Sha256.ShouldBe(Store.Sha256(workbook), folder);
            record.Failure.ShouldBeNull(folder);
            PdfRaster.PageSizes(File.ReadAllBytes(Path.Combine(folder, "excel.pdf"))).Count
                .ShouldBe(record.Sheets.Sum(static sheet => sheet.Pages), folder);

            using ZipArchive package = ZipFile.OpenRead(workbook);
            foreach (ZipArchiveEntry entry in package.Entries)
            {
                using var reader = new StreamReader(entry.Open());
                string text = reader.ReadToEnd().Replace("\0", string.Empty, StringComparison.Ordinal);
                Trace().Match(text).Value.ShouldBeEmpty(folder + ": " + entry.FullName);
            }
        }
    }

    [Fact]
    public void Every_reason_names_a_part_of_the_engine()
    {
        Dictionary<string, Seen> reasons = Store.Read<Dictionary<string, Seen>>(Store.PublicReasons)!;

        reasons.ShouldNotBeEmpty();
        reasons.Values.Select(static seen => seen.Area).Except(Areas.All, StringComparer.Ordinal).ShouldBeEmpty();
        reasons.Keys.Where(static id => id.Length > 1 && id[1] == '-')
            .ShouldBeEmpty("what belongs to others stays in the store");
    }

    [GeneratedRegex(@"[A-Za-z]:\\+Users|absPath|file:///|/Users/|refreshedBy=""(?!Rendlio"")|<dc:creator>(?!Rendlio<)|<cp:lastModifiedBy>(?!Rendlio<)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Trace();

    private static Census Count(string cells, string setup)
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xlsx");
        File.WriteAllBytes(file, ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", Names),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", Relations),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", "<worksheet><cols><col min=\"1\"/></cols><sheetData><row r=\"1\">" + cells + "</row></sheetData>" + setup + "</worksheet>"),
            ZipEntrySpec.Text("xl/worksheets/sheet2.xml", "<worksheet><sheetData/></worksheet>")));
        try
        {
            return Census.Of(file);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static PublishedTable Published(params WorkbookResult[] results) =>
        Table.Of(results, new Dictionary<string, Seen>(), "2026-12-29");

    private static Seen Noted(WorkbookResult result, string reason) =>
        new(reason, Areas.All[0], result.Likeness, result.OurPages, result.WordsMissing, result.WordsExtra);

    private static PageResult Page(double likeness) => new("S", 1, 1, 1, likeness, 0, 0);

    private static WorkbookResult Result(string id, Group group) =>
        new(id, group, "Title of " + id, 10, 0, null, 0, "1.0", "16.0", 0, 0, [Page(50.0) with { Sheet = "Sheet of " + id }], new Difference(FirstDifference.Word, "word of " + id));

    private static Difference? Named(PageText excel, PageText ours) =>
        FirstDifference.Of([new PageTexts(Page(50.0), excel, ours)]);

    private static PageText Words(params (string Text, double Left, double Baseline)[] words) =>
        new(1, 595, 842, [.. words.Select(static word => new NormalisedToken(
            1, (int)word.Baseline, word.Text, word.Left, word.Baseline, new RectPt(word.Left, word.Baseline - 8, 30, 10)))]);

    /// <summary>A page with bars on it, some pixels further down, or nothing at all.</summary>
    private static RasterPage Raster(int? down)
    {
        const int width = 400;
        const int height = 600;
        byte[] gray = new byte[width * height];
        Array.Fill(gray, byte.MaxValue);
        for (int bar = 0; down is not null && bar < 8; bar++)
        {
            for (int row = 0; row < 12; row++)
            {
                gray.AsSpan((((bar * 50) + 40 + down.Value + row) * width) + 60, 40 + (30 * bar)).Clear();
            }
        }

        byte[] rgb = new byte[gray.Length * 3];
        for (int at = 0; at < gray.Length; at++)
        {
            rgb.AsSpan(at * 3, 3).Fill(gray[at]);
        }

        return new RasterPage(width, height, 192, 288, rgb, gray);
    }
}
