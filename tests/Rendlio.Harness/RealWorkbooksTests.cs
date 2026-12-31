using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Harness.RealWorkbooks;
using Group = Rendlio.Harness.RealWorkbooks.Group;
using Program = Rendlio.Harness.RealWorkbooks.Program;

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

    /// <summary>
    /// The number for workbooks as people have them is the same with the hard ones and without: only so can it be
    /// compared with last week's. Theirs stands beside it, in the table, on the page to look at and in what a run says.
    /// </summary>
    [Fact]
    public void The_hard_ones_have_a_number_of_their_own_and_are_in_no_other()
    {
        WorkbookResult[] people = [Result("invoice", Group.Ours), Result("PUB-0001", Group.Corpus) with { Pages = [Page(70.0)] }];
        WorkbookResult[] results = [.. people, Hard("edge-tender", 20.0), Hard("edge-form", 30.0)];
        PublishedTable without = Published(people);

        PublishedTable table = Published(results);

        table.Together.ShouldBe(without.Together);
        table.Workbooks.Select(static workbook => workbook.Id).ShouldBe(["invoice", "PUB-0001"]);
        table.Groups[Group.Hard].ShouldBe(GroupResult.Of(results[2..]));
        table.HardWorkbooks!.Select(static workbook => workbook.Id).ShouldBe(["edge-tender", "edge-form"]);
        without.HardWorkbooks.ShouldBeNull("a run without them says nothing of them");

        string page = Table.Markdown(table, results);
        page.ShouldContain("**60.0 of 100.** That is how alike the pages of 2 real workbooks are");
        page.ShouldContain("\n**The hard ones: 25.0 of 100**, over 2 more workbooks");
        page.ShouldContain("| **Together** | 2 | 60.0 | 0 | 2 | 2 |\n| **The hard ones, by themselves** | 2 | 25.0 | 0 | 2 | 2 |\n");
        page.IndexOf("| `edge-tender` ", StringComparison.Ordinal).ShouldBeGreaterThan(page.IndexOf("## The hard workbooks, worst first", StringComparison.Ordinal));
        page.ShouldContain("**`edge-form`**");
        Table.Markdown(without, people).ShouldNotContain("hard");
        JsonSerializer.Serialize(table, Store.Json).ShouldNotContain("\"named\"");

        string look = LookPage.Html(new Store("/store", "/store/out"), results, new Dictionary<string, Seen>(), "2026-12-31", whole: true);
        look.ShouldContain("<b>60.0 of 100</b> over the 2 workbooks that everybody may have, and their 2 pages. "
            + "<b>25.0 of 100</b> over the 2 hard ones by themselves, and their 2 pages. Of the first 2: Every page alike: 0.");
        string[] order = ["#invoice", "#PUB-0001", "The hard ones, by themselves", "#edge-tender", "#edge-form"];
        int[] places = [.. order.Select(one => look.IndexOf(one, StringComparison.Ordinal))];
        places.ShouldBe([.. places.Order()], "the hard ones are the worst and stand behind the others");
        places[0].ShouldBeGreaterThan(0);
    }

    /// <summary>Each number is held against its own rows: a page of a hard workbook that is worse is worse.</summary>
    [Fact]
    public void The_hard_ones_are_compared_with_their_own_rows()
    {
        WorkbookResult invoice = Result("invoice", Group.Ours);
        PublishedTable before = Published(invoice, Hard("edge-tender", 20.0), Hard("edge-form", 30.0));

        PublishedTable now = Published(invoice, Hard("edge-tender", 26.0), Hard("edge-form", 28.0));
        Movement.Worse(before, now, everything: true).ShouldBe(["edge-form: page 1 of 'S' 30.0 -> 28.0"]);
        Movement.Of(before, now, whole: true).ShouldBe(
        [
            "Likeness 50.0 -> 50.0 over 1 workbooks",
            "Every page alike 0 -> 0, as many pages as Excel on every sheet 1 -> 1, every number and word there 1 -> 1",
            "The hard ones, by themselves: 25.0 -> 27.0 over 2 workbooks",
            "  Our own, made in Excel: 50.0 -> 50.0 over 1",
            "  worse   edge-form  30.0 -> 28.0",
            "  better  edge-tender  20.0 -> 26.0",
        ]);

        PublishedTable first = Published(invoice);
        Movement.Of(first, before, whole: true)[2].ShouldBe("The hard ones, by themselves: 25.0 over 2 workbooks", "nobody has published them yet");
        Movement.Of(first, before, whole: true)[0].ShouldBe("Likeness 50.0 -> 50.0 over 1 workbooks", "the other number is over the same as before");
        Movement.Worse(before, first, everything: true).ShouldBeEmpty("a store may be without them");
        Movement.Of(before, first, whole: true)[2].ShouldBe("The hard ones, by themselves: not measured now (the published table has 2)");
        Movement.Gone(before, first).ShouldBe(["edge-tender", "edge-form"], "and such a run is no table to publish");

        PublishedTable one = Published(invoice, Hard("edge-form", 30.0));
        Movement.Worse(before, one, everything: true).ShouldBe(["The hard ones, by themselves: 2 in the table, 1 now"]);
        Movement.Of(before, one, whole: true)[2].ShouldBe(
            "The hard ones, by themselves: 30.0 over 1 workbooks; these are in the published table and were not measured now: edge-tender");
        Movement.Of(one, before, whole: true)[2].ShouldBe(
            "The hard ones, by themselves: 25.0 over 2 workbooks; new, so that no number from before can be compared with: edge-tender");
    }

    /// <summary>
    /// They are not in the repository, so the repository says which ones they are. Another file under the same name, one
    /// too few and one too many would each be a number over other workbooks.
    /// </summary>
    [Fact]
    public void The_hard_workbooks_are_the_ones_the_repository_names()
    {
        string folder = Directory.CreateTempSubdirectory("hard-").FullName;
        try
        {
            string tender = Put("edge-tender", "one");
            string form = Put("edge-form", "two");
            Dictionary<string, string> sums = new(StringComparer.Ordinal) { ["edge-tender"] = Store.Sha256(tender), ["edge-form"] = Store.Sha256(form) };

            IReadOnlyList<Workbook> found = Workbooks.Hard(folder, sums);

            found.Select(static workbook => (workbook.Id, workbook.Group)).ShouldBe([("edge-form", Group.Hard), ("edge-tender", Group.Hard)]);
            Workbooks.ExcelFiles(new Store("/store", "/store/out"), found[0]).ShouldBe(
                (Path.Combine(folder, "edge-form", "excel.pdf"), Path.Combine(folder, "edge-form", "excel.json")), "beside the workbook, as with our own");
            Workbooks.Hard(null, sums).ShouldBeEmpty("a store without them");

            File.WriteAllText(form, "made anew");
            Refused().ShouldContain("edge-form has the SHA-256 " + Store.Sha256(form));
            Directory.Delete(Path.GetDirectoryName(form)!, recursive: true);
            Refused().ShouldContain("edge-form is not there");
            sums.Remove("edge-form");
            sums.Remove("edge-tender");
            Refused().ShouldContain("edge-tender has the SHA-256");

            string Refused() => Should.Throw<StoreException>(() => Workbooks.Hard(folder, sums)).Message;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        string Put(string id, string content)
        {
            string file = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, id)).FullName, "input.xlsx");
            File.WriteAllText(file, content);
            return file;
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
        Movement.Of(now, now, whole: false).ShouldBe(["None of those that were measured differs from the published table."]);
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

    /// <summary>What a run on GitHub ends red for: the number of a long workbook does not show one page of it.</summary>
    [Fact]
    public void One_spoiled_page_is_worse_where_the_number_of_its_workbook_stands_still()
    {
        WorkbookResult result = Result("price-list", Group.Ours) with { Pages = [.. Enumerable.Range(1, 2000).Select(At)] };
        PublishedTable before = Published(result);
        PublishedTable spoiled = Published(result with { Pages = [.. result.Pages.Select(static page => page.Page == 17 ? page with { Likeness = 3.0 } : page)] });
        PublishedTable gone = Published(result with { Pages = [.. result.Pages.Select(static page => page.Page > 1998 ? page with { Ours = null, Likeness = 0.0 } : page)] });

        spoiled.Workbooks[0].Likeness.ShouldBe(before.Workbooks[0].Likeness, "or this says nothing");
        Movement.Worse(before, spoiled, everything: true).ShouldBe(["price-list: page 17 of 'S' 50.0 -> 3.0"]);
        Movement.Of(before, spoiled, whole: false).ShouldBe(["  moved   single pages of price-list"]);
        Movement.Worse(before, gone, everything: true)
            .ShouldBe(["price-list: page 1999 of 'S' 50.0 -> missing and 1 more pages, pages missing or too many 0 -> 2"]);
        Movement.Worse(before, before, everything: true).ShouldBeEmpty();
        Movement.Worse(spoiled, before, everything: true).ShouldBeEmpty("better is not worse");
        Movement.Worse(null, spoiled, everything: true).ShouldBeEmpty("there is nothing to be worse than");

        static PageResult At(int page) => new("S", page, page, page, 50.0, 0, 0);
    }

    [Theory]
    [InlineData(49.5, 0, 0, null)]
    [InlineData(49.4, 0, 0, "page 1 of 'S' 50.0 -> 49.4")]
    [InlineData(50.0, 1, 0, "words missing or too many 0 -> 1")]
    [InlineData(60.0, 0, 2, "words missing or too many 0 -> 2")]
    public void A_page_may_lose_what_nobody_sees_and_no_word(double likeness, int missing, int extra, string? said)
    {
        WorkbookResult result = Result("invoice", Group.Ours) with { Pages = [Page(50.0)] };

        IReadOnlyList<string> worse = Movement.Worse(
            Published(result),
            Published(result with { Pages = [Page(likeness)], WordsMissing = missing, WordsExtra = extra }),
            everything: true);

        worse.ShouldBe(said is null ? [] : ["invoice: " + said]);
    }

    /// <summary>The numbers of the pages stand in the table as text, and are read again to be compared.</summary>
    [Fact]
    public void What_is_worse_is_read_and_said_alike_where_a_comma_is_the_decimal_point()
    {
        WorkbookResult result = Result("invoice", Group.Ours) with { Pages = [Page(50.0)] };
        PublishedTable before = Published(result);
        PublishedTable now = Published(result with { Pages = [Page(49.4)], WordsMissing = 1200 });

        HostileNumberCulture.Run(() => Movement.Worse(before, now, everything: true))
            .ShouldBe(["invoice: page 1 of 'S' 50.0 -> 49.4, words missing or too many 0 -> 1200"]);
        HostileNumberCulture.Run(() => Movement.Worse(before, before, everything: true)).ShouldBeEmpty();
    }

    [Fact]
    public void A_page_too_many_is_worse_and_a_sheet_under_another_name_is_not()
    {
        WorkbookResult result = Result("invoice", Group.Ours) with { Pages = [Page(50.0)] };
        PublishedTable before = Published(result);

        Movement.Worse(before, Published(result with { Pages = [Page(50.0), Page(0.0) with { Page = 2, Excel = null }] }), everything: true)
            .ShouldBe(["invoice: pages missing or too many 0 -> 1"]);
        Movement.Worse(before, Published(result with { Pages = [Page(50.0) with { Sheet = null }] }), everything: true).ShouldBeEmpty();
        Movement.Worse(before, Published(result with { Pages = [Page(20.0) with { Sheet = null }] }), everything: true)
            .ShouldBe(["invoice: 50.0 -> 20.0"]);
    }

    /// <summary>
    /// A push to main is red for a loss, and for nothing the published table will say within the hour; the same small fall is
    /// red in a pull request.
    /// </summary>
    [Fact]
    public void On_main_a_small_fall_is_a_warning_and_a_loss_is_red()
    {
        WorkbookResult result = Result("invoice", Group.Ours) with { Pages = [.. Enumerable.Range(1, 100).Select(static page => At(page, 50.0))], WordsMissing = 1530 };

        Red(At(7, 20.0)).ShouldBeEmpty("one page of a hundred");
        Movement.Worse(Published(result), Published(With(At(7, 20.0))), everything: true).ShouldBe(["invoice: page 7 of 'S' 50.0 -> 20.0"]);
        Lost(result with { Pages = [.. result.Pages.Select(static page => page with { Likeness = 49.0 })] }).ShouldBeEmpty("a number may fall by one point");
        Lost(result with { Pages = [.. result.Pages.Select(static page => page with { Likeness = 48.9 })] }).ShouldBe(["Our own, made in Excel: 50.0 -> 48.9"]);
        Lost(result with { Pages = [.. result.Pages.Select(static page => page with { Ours = null, Likeness = 0.0 })] })[0].ShouldBe("invoice: no document any more");

        // One page fewer, whose lines stand on the page before: 19 words more are missing, of the 200 on it.
        PageResult gone = At(100, 0.0) with { Ours = null, WordsMissing = 200 };
        Red(gone, wordsMissing: 1549).ShouldBeEmpty();
        Movement.Worse(Published(result), Published(With(gone) with { WordsMissing = 1549 }), everything: true)
            .ShouldBe(["invoice: page 100 of 'S' 50.0 -> missing, pages missing or too many 0 -> 1, words missing or too many 1530 -> 1549"]);
        Red(gone, wordsMissing: 1629).ShouldBeEmpty();
        Red(gone, wordsMissing: 1630).ShouldBe(["invoice: page 100 of 'S' is gone, words missing 1530 -> 1630"]);
        Red(gone with { WordsMissing = 0 }).ShouldBe(["invoice: page 100 of 'S' is gone, words missing 1530 -> 1530"], "a picture has no words to stand elsewhere");

        Movement.Lost(null, Published(result), [result], everything: true).ShouldBeEmpty();
        Movement.Lost(Published(result), Published(), [], everything: true).ShouldBe(["Our own, made in Excel: 1 in the table, 0 now"]);

        WorkbookResult With(PageResult page) => result with { Pages = [.. result.Pages.Select(one => one.Page == page.Page ? page : one)] };
        IReadOnlyList<string> Red(PageResult page, int wordsMissing = 1530) => Lost(With(page) with { WordsMissing = wordsMissing });
        IReadOnlyList<string> Lost(WorkbookResult now) => Movement.Lost(Published(result), Published(now), [now], everything: true);
        static PageResult At(int page, double likeness) => new("S", page, page, page, likeness, 0, 0);
    }

    [Fact]
    public void What_a_push_to_main_says_stands_beside_the_run_as_well()
    {
        string[] worse = ["invoice: page 7 of '50% off' 50.0 -> 20.0", "survey: words missing or too many 0 -> 1"];

        IReadOnlyList<string> said = Movement.SaidOnMain(worse, []);
        said.Take(3).ShouldBe(["Worse than the published table:", "  " + worse[0], "  " + worse[1]]);
        said[^1].ShouldStartWith("::warning title=Less like Excel than the published table says::invoice: page 7 of '50%25 off' 50.0 -> 20.0%0Asurvey:");
        said[^1].ShouldContain("the published table follows from it");
        Movement.SaidOnMain(worse, ["invoice: no document any more"]).ShouldContain("::error title=Lost on main::invoice: no document any more");
        Movement.SaidOnMain([], []).ShouldBeEmpty();

        string page = Movement.Markdown(["x"], worse, Movement.Published, ["invoice: no document any more"]);
        page.ShouldContain("**Lost on main: 1.**\n\n```text\ninvoice: no document any more\n```\n\n**Worse than the published table: 2.**");
        page.ShouldContain("the published table follows from it");
        page.ShouldNotContain("name it in the description");
    }

    /// <summary>A run that finds no workbook ends red, and one over some of them by name is asked about those only.</summary>
    [Fact]
    public void Nothing_measured_does_not_pass_for_nothing_worse()
    {
        PublishedTable table = Published(
            Result("invoice", Group.Ours), Result("survey", Group.Ours), Result("PUB-0001", Group.Corpus), Result("PUB-0002", Group.Corpus));

        Movement.Worse(table, Published(), everything: true).ShouldBe(["Our own, made in Excel: 2 in the table, 0 now"]);
        Movement.Worse(table, Published(Result("invoice", Group.Ours), Result("survey", Group.Ours)), everything: true)
            .ShouldBeEmpty("a store may be without the public ones");
        Movement.Worse(table, Published(Result("invoice", Group.Ours), Result("survey", Group.Ours), Result("PUB-0002", Group.Corpus)), everything: true)
            .ShouldBe(["Public test workbooks with something on them: 2 in the table, 1 now"]);
        Movement.Worse(table, Published(Result("invoice", Group.Ours)), everything: false).ShouldBeEmpty();
    }

    [Fact]
    public void A_store_without_the_public_ones_says_so_and_does_not_name_them()
    {
        PublishedTable table = Published(Result("invoice", Group.Ours), Result("PUB-0001", Group.Corpus), Result("PUB-0002", Group.Corpus));

        Movement.Of(table, Published(Result("invoice", Group.Ours)), whole: true).ShouldBe(
        [
            "No total, because the public test workbooks were not measured now.",
            "  Our own, made in Excel: 50.0 -> 50.0 over 1",
            "  Public test workbooks with something on them: - over 0 (the published table has 2)",
            "None of those that were measured differs from the published table.",
        ]);
    }

    /// <summary>
    /// A run over the file from GitHub, which goes without PUB-0002 and says so: before and after are over the workbooks
    /// both have, and one that nobody left out is still missing.
    /// </summary>
    [Fact]
    public void A_workbook_that_was_left_out_is_in_neither_number_and_another_missing_one_is_worse()
    {
        PublishedTable before = Published(
            Result("invoice", Group.Ours), One("PUB-0001", 80.0), One("PUB-0002", 20.0), One("PUB-0003", 60.0));
        PublishedTable now = Published(Result("invoice", Group.Ours), One("PUB-0001", 80.0), One("PUB-0003", 60.0));
        string folder = Directory.CreateTempSubdirectory("left-out-").FullName;
        try
        {
            PartOfTable.Of(folder, before, now).ShouldBe((before, []), "without a list everything is there");
            File.WriteAllText(Path.Combine(folder, LeftOut.FileName), "[\"PUB-0002\", \"PUB-0300\"]");

            (PublishedTable? part, IReadOnlyList<string> elsewhere) = PartOfTable.Of(folder, before, now);

            elsewhere.ShouldBe(["PUB-0002"], "PUB-0300 is not in the table, so nothing is compared of it anywhere");
            Movement.Worse(part, now, everything: true).ShouldBeEmpty();
            IReadOnlyList<string> said = Movement.Of(part, now, whole: true);
            said[0].ShouldBe("Likeness " + Table.Number(now.Together.Likeness) + " -> " + Table.Number(now.Together.Likeness) + " over 3 workbooks");
            said.ShouldContain("  Public test workbooks with something on them: 70.0 -> 70.0 over 2");
            said[^1].ShouldBe("No workbook differs from the published table.");

            PublishedTable lacking = Published(Result("invoice", Group.Ours), One("PUB-0001", 80.0));
            (part, elsewhere) = PartOfTable.Of(folder, before, lacking);
            elsewhere.ShouldBe(["PUB-0002"]);
            Movement.Worse(part, lacking, everything: true).ShouldBe(["Public test workbooks with something on them: 2 in the table, 1 now"]);
            Movement.Of(part, lacking, whole: true)[0].ShouldEndWith("were not measured now: PUB-0003");
            PartOfTable.Of(folder, before, before).Elsewhere.ShouldBeEmpty("one that is there is compared, whatever the list says");
            PartOfTable.Of(folder, null, now).ShouldBe((null, []));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        static WorkbookResult One(string id, double likeness) => Result(id, Group.Corpus) with { Pages = [Page(likeness)] };
    }

    /// <summary>
    /// The page of a run names what the file from GitHub goes without. A run over some workbooks by name does not: there
    /// everything else is not compared either.
    /// </summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void The_page_of_a_run_names_the_workbooks_that_were_left_out(bool list, bool byName, bool named)
    {
        PublishedTable published = Store.Read<PublishedTable>(Path.Combine(Store.Benchmarks, "real-files.json"))!;
        string[] ids =
        [
            .. published.Workbooks
                .Select(static workbook => workbook.Id)
                .Where(static id => id.StartsWith("PUB-", StringComparison.Ordinal)),
        ];
        string folder = Directory.CreateTempSubdirectory("left-out-").FullName;
        try
        {
            if (list)
            {
                File.WriteAllText(Path.Combine(folder, LeftOut.FileName), JsonSerializer.Serialize(ids));
            }

            var store = new Store(folder, Path.Combine(folder, "out"));
            Dictionary<string, string> options = byName ? new() { ["--only"] = "invoice" } : [];

            // By name and not by place, so that one more parameter is no reason to fail here.
            Dictionary<string, object?> given = new()
            {
                ["store"] = store,
                ["measured"] = Array.Empty<Workbook>(),
                ["missing"] = Array.Empty<Workbook>(),
                ["whole"] = !byName,
                ["before"] = published,
                ["options"] = options,
            };
            MethodInfo report = typeof(Program).GetMethod("Report", BindingFlags.Static | BindingFlags.NonPublic)!;
            report.Invoke(null, [.. report.GetParameters().Select(parameter => given.GetValueOrDefault(parameter.Name!))]);

            ids.ShouldNotBeEmpty();
            string page = File.ReadAllText(store.Summary);
            page.Contains(LeftOut.Said(ids), StringComparison.Ordinal).ShouldBe(named, page);
            page.Contains("Not compared here", StringComparison.Ordinal).ShouldBe(named, page);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>What is counted out of the rows is what the published table says over all of them.</summary>
    [Fact]
    public void The_rows_of_the_published_table_add_up_to_its_numbers()
    {
        PublishedTable table = Store.Read<PublishedTable>(Path.Combine(Store.Benchmarks, "real-files.json"))!;

        PublishedTable counted = PartOfTable.Without(table, []);

        Asked(counted.Together).ShouldBe(Asked(table.Together));
        Asked(counted.Groups[Group.Corpus]).ShouldBe(Asked(table.Groups[Group.Corpus]));

        static GroupResult Asked(GroupResult result) => result with { PagesAlike = 0, PagesClose = 0, PagesDifferent = 0 };
    }

    [Fact]
    public void The_page_of_a_run_says_first_what_is_worse()
    {
        string[] moved = ["Likeness 50.0 -> 49.0 over 2 workbooks"];

        Movement.Markdown(moved, []).ShouldBe(
            "## How alike the pages are to Excel's\n\nNo page is worse than in the published table.\n\n```text\n" + moved[0] + "\n```\n");
        string red = Movement.Markdown(moved, ["invoice: page 1 of 'S' 50.0 -> 3.0"]);
        red.ShouldContain("**Worse than the published table: 1.**\n\n```text\ninvoice: page 1 of 'S' 50.0 -> 3.0\n```\n");
        red.IndexOf("invoice", StringComparison.Ordinal).ShouldBeLessThan(red.IndexOf(moved[0], StringComparison.Ordinal));
        red.ShouldContain("name it in the description of the change and in the commit's message");
        Movement.Markdown(moved, ["invoice: x"], Movement.Earlier).ShouldContain("**Worse than the earlier run: 1.**");
        Movement.Said([]).ShouldBeEmpty();
        Movement.Said(["invoice: x"]).Take(2).ShouldBe(["Worse than the published table:", "  invoice: x"]);
    }

    /// <summary>Where a build puts the library, on every system, and nothing else that lies there.</summary>
    [Theory]
    [InlineData("runtimes/win-x64/native/rendlio_recalc_shim.dll", true)]
    [InlineData("runtimes/linux-x64/native/librendlio_recalc_shim.so", true)]
    [InlineData("runtimes/linux-x64/native/libHarfBuzzSharp.so", false)]
    [InlineData("licenses/rendlio-recalc-shim-THIRD-PARTY-NOTICES.txt", false)]
    public void A_program_with_the_formula_library_is_known_by_the_library(string file, bool has)
    {
        string folder = Directory.CreateTempSubdirectory("rendlio-cli-").FullName;
        try
        {
            string path = Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, string.Empty);

            RendlioSheetsCli.HasFormulaLibrary(folder).ShouldBe(has);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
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
            "None of those that were measured differs from the published table.",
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
        Comparison.Words([Words(("Not", 50, 60), ("Found", 70, 60))], [Words(("NotFound", 50, 60))])
            .ShouldBe((0, 0), "the same text, split differently");
    }

    /// <summary>The headings of the data sheet are turned by 90 and by 60 degrees: 70 letters in Excel's PDF.</summary>
    [Fact]
    public void Turned_text_is_in_no_count_of_words()
    {
        byte[] pdf = File.ReadAllBytes(Path.Combine(Store.Fixtures, "technical-data-sheet", "excel.pdf"));
        PageText page = TextLayer.Extract(pdf).Pages[0];

        PageText upright = Comparison.Upright(page);

        (page.Tokens.Count - upright.Tokens.Count).ShouldBe(70);
        page.Texts.ShouldContain("H");
        upright.Texts.ShouldContain("GP");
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

            // What fetch.ps1 puts there: the workbooks lie in the store itself, wherever that is.
            File.WriteAllText(Path.Combine(folder, "groups.json"), "{ \"corpus\": \"public\" }");
            Should.Throw<StoreException>(store.Folders).Message.ShouldContain(Path.Combine(folder, "public"));
            Directory.CreateDirectory(Path.Combine(folder, "public"));
            store.Folders().ShouldBe(new GroupFolders(Path.Combine(folder, "public"), null, null));

            File.WriteAllText(Path.Combine(folder, "groups.json"), "{}");
            store.Folders().ShouldBe(new GroupFolders(null, null, null));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A store that names a folder of hard workbooks is asked for every one of them. Left out in silence, a page of theirs
    /// could be worse and nobody would hear of it.
    /// </summary>
    [Fact]
    public void A_store_with_hard_workbooks_has_all_that_the_repository_names()
    {
        string folder = Directory.CreateTempSubdirectory("real-workbooks-").FullName;
        try
        {
            var store = new Store(folder, folder);
            string hard = Path.Combine(folder, "hard");

            File.WriteAllText(Path.Combine(folder, "groups.json"), "{ \"hard\": \"hard\" }");
            Should.Throw<StoreException>(store.Folders).Message.ShouldContain(hard);

            Directory.CreateDirectory(hard);
            store.Folders().ShouldBe(new GroupFolders(null, null, null, hard));
            string refused = Should.Throw<StoreException>(() => Workbooks.Collect(store)).Message;
            Store.HardSums.ShouldNotBeEmpty();
            Store.HardSums.Keys.ShouldAllBe(id => refused.Contains(id + " is not there", StringComparison.Ordinal));

            File.WriteAllText(Path.Combine(folder, "groups.json"), "{}");
            Workbooks.Collect(store).ShouldNotContain(static workbook => workbook.Group == Group.Hard, "a store may be without them");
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
            store.Number("P", ["a", "d"]).ShouldBe(["P-02", "P-01"], "a file that lies in two folders is counted in both");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_workbook_that_is_only_counted_keeps_the_number_from_nobody()
    {
        IReadOnlyList<Workbook> workbooks =
        [
            new("invoice", Group.Ours, "Invoice", "a", "1", Census.Unreadable),
            new("PUB-0011", Group.Corpus, "46535", "b", "2", Census.Unreadable),
            new("P-01", Group.Private, "Somebody's", "c", "3", Census.Unreadable),
            new("edge-form", Group.Hard, "edge-form", "d", "4", Census.Unreadable),
        ];

        Program.HasWhatIsAskedFor(workbooks, null, []).ShouldBeTrue();
        Program.HasWhatIsAskedFor(workbooks, null, ["P-01"]).ShouldBeTrue("the number is not made of it");
        Program.HasWhatIsAskedFor(workbooks, null, ["PUB-0011"]).ShouldBeFalse();
        Program.HasWhatIsAskedFor(workbooks, ["invoice"], ["PUB-0011"]).ShouldBeTrue("nobody asked for it");
        Program.HasWhatIsAskedFor(workbooks, ["invoice", "P-01"], ["P-01"]).ShouldBeFalse();

        Program.HasWhatIsAskedFor(workbooks, null, ["edge-form"]).ShouldBeFalse("the second number is asked for too");
        Program.HasTheFirstNumber(workbooks, ["edge-form", "P-01"]).ShouldBeTrue("the first one is not made of it");
        Program.HasTheFirstNumber(workbooks, ["PUB-0011"]).ShouldBeFalse();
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

    private static WorkbookResult Hard(string id, double likeness) => Result(id, Group.Hard) with { Title = id, Pages = [Page(likeness)] };

    private static Difference? Named(PageText excel, PageText ours) =>
        FirstDifference.Of([new PageTexts(Page(50.0), excel, ours)]);

    private static PageText Words(params (string Text, double Left, double Baseline)[] words) =>
        new(1, 595, 842, [.. words.Select(static word => new NormalisedToken(
            1, (int)word.Baseline, word.Text, word.Left, word.Baseline, new RectPt(word.Left, word.Baseline - 8, 30, 10)))]);
}
