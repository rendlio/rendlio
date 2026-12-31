using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Rendlio.Harness.RealWorkbooks;
using SkiaSharp;
using Group = Rendlio.Harness.RealWorkbooks.Group;

namespace Rendlio.Harness;

/// <summary>
/// The comparison of real workbooks as it is run: from the file to the number, and from the number to what
/// somebody reads.
/// </summary>
public sealed class RealWorkbooksRunTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("real-workbooks-").FullName;

    private Store Store => new(_folder, Path.Combine(_folder, "out"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>
    /// The program itself, as run.ps1 calls it: two sheets, converted, every page held beside Excel's, and the
    /// page to look at. A second run gives the same result.
    /// </summary>
    [Fact]
    public void One_workbook_is_measured_on_every_page_and_twice_the_same()
    {
        const string Id = "time-sheet";
        File.WriteAllText(Path.Combine(_folder, "groups.json"), "{}");
        ExcelRecord excel = Store.Read<ExcelRecord>(Path.Combine(Store.Fixtures, Id, "excel.json"))!;

        (int exit, string output) = Program("measure", "--store", _folder, "--out", Store.Output, "--only", Id);
        string file = Path.Combine(Store.OurFolder(Id), "result.json");

        exit.ShouldBe(0, output);
        output.ShouldNotContain("Likeness ", customMessage: "a part has no total");
        string first = File.ReadAllText(file);
        WorkbookResult result = Store.Read<WorkbookResult>(file)!;
        result.Refused.ShouldBeNull();
        result.ExitCode.ShouldBeInRange(0, 2);
        result.Engine.ShouldNotBeEmpty();
        result.ExcelPages.ShouldBe(excel.Sheets.Sum(static sheet => sheet.Pages));
        result.Pages.Select(static page => page.Sheet).Distinct()
            .ShouldBe(excel.Sheets.Where(static sheet => sheet.Pages > 0).Select(static sheet => (string?)sheet.Name));
        result.Pages.Where(static page => page.Ours is not null).ShouldAllBe(static page => page.Likeness > 0.0 && page.Likeness <= 100.0);

        string html = File.ReadAllText(Store.LookPage);
        html.ShouldContain("Some of the workbooks only");
        html.ShouldContain("src=\"ours/" + Id + "/0001-excel.webp\"");
        html.ShouldContain("src=\"ours/" + Id + "/0001-ours.webp\"");
        File.Exists(Comparison.Picture(Store.OurFolder(Id), 0, "excel")).ShouldBeTrue();
        File.Exists(Comparison.Picture(Store.OurFolder(Id), 0, "ours")).ShouldBeTrue();

        Program("measure", "--store", _folder, "--out", Store.Output, "--only", Id).Exit.ShouldBe(0);
        File.ReadAllText(file).ShouldBe(first);
    }

    /// <summary>
    /// A change is compared with what it started from, when main has moved since the table was written: the run before
    /// it left its table in its folder, and a workbook that stood higher there is named with both numbers.
    /// </summary>
    [Fact]
    public void A_workbook_that_stood_higher_in_an_earlier_run_is_named()
    {
        const string Id = "time-sheet";
        File.WriteAllText(Path.Combine(_folder, "groups.json"), "{}");
        string earlier = Path.Combine(_folder, "earlier");
        Program("measure", "--store", _folder, "--out", earlier, "--only", Id).Exit.ShouldBe(0);
        string file = Path.Combine(earlier, "real-files.json");
        PublishedTable was = Store.Read<PublishedTable>(file)!;
        PublishedWorkbook workbook = was.Workbooks.Single();
        Store.Write(file, was with { Workbooks = [workbook with { Likeness = 99.0 }] });

        (int exit, string output) = Program("measure", "--store", _folder, "--out", Store.Output, "--only", Id, "--against", earlier);

        exit.ShouldBe(0, output);
        output.ShouldContain("  worse   " + Id + "  99.0 -> " + Table.Number(workbook.Likeness));
        (exit, output) = Program("measure", "--store", _folder, "--out", Store.Output, "--only", Id, "--against", _folder);
        exit.ShouldBe(2);
        output.ShouldContain("There is no real-files.json in " + _folder);
    }

    /// <summary>
    /// A spoiled page, from the file to the exit code: beside Excel's page of another workbook nothing on ours is in
    /// its place, and the published table says 40 and more for this one.
    /// </summary>
    [Fact]
    public void A_page_that_is_worse_than_the_table_says_ends_a_run_red_when_that_is_asked()
    {
        const string Id = "PUB-0279";
        string entry = Directory.CreateDirectory(Path.Combine(_folder, "public", Id)).FullName;
        File.WriteAllText(Path.Combine(_folder, "groups.json"), "{ \"corpus\": \"public\" }");
        File.WriteAllText(Path.Combine(entry, "meta.yaml"), "title: \"Spoiled\"\n");
        File.Copy(Path.Combine(Store.Fixtures, "invoice", "input.xlsx"), Path.Combine(entry, "workbook.xlsx"));
        Workbook workbook = Workbooks.Collect(Store).Single(static workbook => workbook.Id == Id);
        (string pdf, string answer) = Workbooks.ExcelFiles(Store, workbook);
        Store.Write(answer, Store.Read<ExcelRecord>(Path.Combine(Store.Fixtures, "invoice", "excel.json"))!);
        File.Copy(Path.Combine(Store.Fixtures, "meeting-minutes", "excel.pdf"), pdf);

        (int exit, string output) = Program("measure", "--store", _folder, "--out", Store.Output, "--only", Id, "--no-worse");

        exit.ShouldBe(1, output);
        output.ShouldContain("Worse than the published table:");
        output.ShouldContain("  " + Id + ": ");
        File.ReadAllText(Store.Summary).ShouldContain("**Worse than the published table: 1.**");

        (exit, output) = Program("measure", "--store", _folder, "--out", Store.Output, "--only", Id, "--floor");
        exit.ShouldBe(0, "a push to main, whose table follows: " + output);
        output.ShouldContain("::warning title=Less like Excel than the published table says::" + Id + ": ");
        Program("measure", "--store", _folder, "--out", Store.Output, "--only", Id).Exit.ShouldBe(0, "nobody asked");
    }

    [Theory]
    [InlineData("--only", "no-such-workbook", "No such workbook: no-such-workbook")]
    [InlineData("--publish", null, "Not published")]
    public void What_cannot_be_done_is_said_and_is_no_success(string option, string? value, string said)
    {
        // Without a workbook there is nothing to convert, so the last line is all this waits for.
        File.WriteAllText(Path.Combine(_folder, "groups.json"), "{}");
        string[] more = value is null ? ["--only", "time-sheet", option] : [option, value];

        (int exit, string output) = Program(["measure", "--store", _folder, "--out", Store.Output, .. more]);

        exit.ShouldNotBe(0);
        output.ShouldContain(said);
    }

    [Fact]
    public void Excels_page_against_itself_is_a_hundred_and_against_another_is_not()
    {
        byte[] pdf = File.ReadAllBytes(Path.Combine(Store.Fixtures, "time-sheet", "excel.pdf"));
        IReadOnlyList<(double WidthPt, double HeightPt)> sizes = PdfRaster.PageSizes(pdf);

        RasterPage[] pages = Pages();
        RasterPage[] again = Pages();

        pages.Length.ShouldBe(2);
        PageLikeness.Compare(pages[0], again[0]).ShouldBe(100.0);
        PageLikeness.Compare(pages[1], again[1]).ShouldBe(100.0);
        PageLikeness.Compare(pages[0], again[1]).ShouldBeLessThan(100.0);

        RasterPage[] Pages() => [.. PdfRaster.Bitmaps(pdf, [0, 1]).Select((bitmap, at) => PdfRaster.Page(bitmap, sizes[at]))];
    }

    /// <summary>
    /// Three sheets of ours, and Excel prints the first and the last: the page of the last one is shown beside
    /// Excel's page of the last one, and the page of the one between them stands alone at the end.
    /// </summary>
    [Fact]
    public async Task A_sheet_that_only_we_print_takes_no_picture_from_another()
    {
        string ours = Path.Combine(Store.Fixtures, "profit-and-loss-de");
        ExcelRecord record = Store.Read<ExcelRecord>(Path.Combine(ours, "excel.json"))!;
        string file = Path.Combine(ours, "input.xlsx");
        var workbook = new Workbook("P-01", Group.Private, "P-01", file, Store.Sha256(file), Census.Of(file));
        (string pdf, string answer) = Workbooks.ExcelFiles(Store, workbook);
        record.Sheets.Select(static sheet => sheet.Pages).ShouldBe([1, 1, 1], "or this says nothing");
        Store.Write(answer, record with { Sheets = [record.Sheets[0], record.Sheets[1] with { Pages = 0 }, record.Sheets[2]] });
        File.Copy(Path.Combine(Store.Fixtures, "time-sheet", "excel.pdf"), pdf);

        WorkbookResult result = await Comparison.Run(Store, workbook);

        result.Pages.Select(static page => (page.Sheet, page.Excel, page.Ours)).ShouldBe(
        [
            (record.Sheets[0].Name, 1, 1), (record.Sheets[2].Name, 2, 3), (record.Sheets[1].Name, null, 2),
        ]);
        string folder = Store.OurFolder(workbook.Id);
        byte[] document = File.ReadAllBytes(Engine.Pdf(folder));
        for (int at = 0; at < result.Pages.Count; at++)
        {
            using SKBitmap page = PdfRaster.Bitmaps(document, [result.Pages[at].Ours!.Value - 1]).Single();
            using SKData picture = page.Encode(SKEncodedImageFormat.Webp, 80);
            File.ReadAllBytes(Comparison.Picture(folder, at, "ours")).SequenceEqual(picture.ToArray())
                .ShouldBeTrue("the picture of sheet '" + result.Pages[at].Sheet + "' has to be page " + result.Pages[at].Ours + " of our document");
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    public void Pages_are_drawn_in_the_order_of_the_document_or_not_at_all(int first, int second)
    {
        byte[] pdf = File.ReadAllBytes(Path.Combine(Store.Fixtures, "time-sheet", "excel.pdf"));

        Should.Throw<ArgumentException>(() => PdfRaster.Bitmaps(pdf, [first, second]));
    }

    [Fact]
    public void Bytes_that_are_no_document_have_no_pages() =>
        PdfRaster.PageSizes(Encoding.ASCII.GetBytes("this is no PDF")).ShouldBeEmpty();

    [Fact]
    public async Task A_workbook_excel_refuses_is_said_and_not_converted()
    {
        Workbook workbook = Private("refused.xlsx", "x");
        Answer(workbook, "Excel does not open it");

        WorkbookResult result = await Comparison.Run(Store, workbook);

        result.Refused.ShouldBe("Excel does not open it");
        result.Pages.ShouldBeEmpty();
        File.Exists(Engine.Pdf(Store.OurFolder(workbook.Id))).ShouldBeFalse();
        GroupResult.Of([result]).Workbooks.ShouldBe(0, "it is in no number");
    }

    [Fact]
    public async Task A_workbook_excel_has_not_printed_is_not_measured_against_nothing()
    {
        Workbook workbook = Private("new.xlsx", "x");

        (await Should.ThrowAsync<InvalidOperationException>(() => Comparison.Run(Store, workbook)))
            .Message.ShouldContain(workbook.Id);
    }

    [Fact]
    public async Task A_run_that_is_called_off_ends_as_called_off()
    {
        string folder = Path.Combine(Store.Fixtures, "invoice");
        string file = Path.Combine(folder, "input.xlsx");
        var workbook = new Workbook("invoice", Group.Ours, "invoice", file, Store.Sha256(file), Census.Of(file));

        await Should.ThrowAsync<OperationCanceledException>(
            () => Comparison.Run(Store, workbook, new CancellationToken(canceled: true)));

        File.Exists(Engine.Pdf(Store.OurFolder("invoice"))).ShouldBeFalse();
    }

    /// <summary>What lies in somebody's folder is found, numbered, and planned without its name.</summary>
    [Fact]
    public void Private_workbooks_are_taken_once_and_planned_by_number()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_folder, "own")).FullName;
        File.WriteAllText(Path.Combine(folder, "salaries.xlsx"), "one");
        File.WriteAllText(Path.Combine(folder, "salaries copy.xlsx"), "one");
        File.WriteAllText(Path.Combine(folder, "~$salaries.xlsx"), "Excel has it open");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "no workbook");
        File.WriteAllText(Path.Combine(folder, "WITH MACROS.XLSM"), "two");
        File.WriteAllText(Path.Combine(_folder, "groups.json"), JsonSerializer.Serialize(new { @private = folder }));

        Workbook[] own = [.. Workbooks.Collect(Store).Where(static workbook => workbook.Group == Group.Private)];
        ExcelPlan plan = Workbooks.Plan(Store, own);

        own.Select(static workbook => workbook.Id).Order().ShouldBe(["P-01", "P-02"]);
        own.ShouldAllBe(static workbook => workbook.Census == Census.Unreadable, "a damaged file is Excel's to refuse");
        plan.Workbooks.Count.ShouldBe(2);
        plan.Workbooks.ShouldAllBe(static planned => planned.Quiet, "Excel's own words may hold the name");
        foreach (PlannedWorkbook planned in plan.Workbooks)
        {
            (planned.Pdf + planned.Record).ShouldNotContain("salaries");
        }
    }

    [Fact]
    public void Excel_is_asked_once_for_the_same_bytes_and_again_for_others()
    {
        Workbook workbook = Private("book.xlsx", "x");
        (string pdf, _) = Workbooks.ExcelFiles(Store, workbook);
        bool Waits(Workbook one) => Workbooks.Plan(Store, [one]).Workbooks.Count == 1;

        Waits(workbook).ShouldBeTrue("nobody has asked yet");
        Answer(workbook, failure: null);
        Waits(workbook).ShouldBeTrue("the record is there and the PDF is not");
        File.WriteAllText(pdf, "%PDF-1.7");
        Waits(workbook).ShouldBeFalse();
        Waits(workbook with { Sha256 = "other bytes" }).ShouldBeTrue();

        File.Delete(pdf);
        Answer(workbook, "Excel does not open it");
        Waits(workbook).ShouldBeFalse("a refusal is an answer");
    }

    [Fact]
    public void Each_kind_of_first_difference_is_named_as_what_it_is()
    {
        PageText page = Words(("Name", 50, 60), ("Amount", 200, 60), ("Alder", 50, 80));
        PageText lower = Words(("Name", 50, 60), ("Amount", 200, 60), ("Alder", 50, 92));
        PageText shorter = Words(("Name", 50, 60), ("Amount", 200, 60));
        PageText longer = Words(("Name", 50, 60), ("Amount", 200, 60), ("Alder", 50, 80), ("Birch", 50, 100));

        First((page, Words(("Name", 62, 60), ("Amount", 212, 60), ("Alder", 62, 80)))).Kind.ShouldBe(FirstDifference.Start);
        First((page, lower)).ShouldBe(new(FirstDifference.Rows, "sheet 'S', page 1: from 'Alder' on, words stand 12 pt too low"));
        First((page, shorter)).ShouldBe(new(FirstDifference.Word, "sheet 'S', page 1: 'Alder' is missing"));
        First((page, shorter), (shorter, page)).ShouldBe(new(FirstDifference.PageBreak, "sheet 'S', page 1: 'Alder' is on another page"));
        First((page, longer)).ShouldBe(new(FirstDifference.ExtraWord, "sheet 'S', page 1: 'Birch' is printed, and Excel does not print it"));
        First((page, longer), (longer, page)).ShouldBe(new(FirstDifference.PageBreak, "sheet 'S', page 1: 'Birch' belongs on another page"));
        First((page, page with { WidthPt = 842, HeightPt = 595 })).ShouldBe(new(FirstDifference.Paper, "sheet 'S', page 1: is 842 x 595 pt, Excel's is 595 x 842 pt"));
        First((page, null)).ShouldBe(new(FirstDifference.Pages, "sheet 'S', page 1: not printed, and Excel prints it"));
        First((null, page)).ShouldBe(new(FirstDifference.Pages, "sheet 'S', page 1: printed, and Excel does not print it"));
        FirstDifference.Of([new PageTexts(new PageResult("S", 1, 1, 1, 100.0, 0, 0), page, page)]).ShouldBeNull();
    }

    /// <summary>The page to look at shows names that come out of files, so none of them may be markup.</summary>
    [Fact]
    public void The_page_to_look_at_has_the_worst_first_and_shows_names_as_names()
    {
        const string Name = "<script>alert(1)</script> & \"co\"";
        WorkbookResult bad = Result("bad", 10.0) with { Title = Name, First = new Difference(FirstDifference.Word, Name) };
        WorkbookResult lacking = Result("lacking", 0.0) with { Pages = [new PageResult(Name, 1, 1, null, 0.0, 3, 0)] };
        WorkbookResult refused = Result("refused", 0.0) with { Pages = [], Refused = Name };

        string html = LookPage.Html(Store, [Result("good", 95.0), bad, lacking, refused], new Dictionary<string, Seen>(), "2026-12-29", whole: true);

        html.ShouldNotContain("<script>");
        html.ShouldContain("&lt;script&gt;");
        html.ShouldContain("<b>35.0 of 100</b> over the 3 workbooks", customMessage: "the refused one is in no number");
        html.ShouldContain("Rendlio Sheets prints no such page.");
        int Section(string id) => html.IndexOf("<section id=\"" + id + "\"", StringComparison.Ordinal);
        Section("lacking").ShouldBeGreaterThan(0);
        Section("bad").ShouldBeGreaterThan(Section("lacking"));
        Section("good").ShouldBeGreaterThan(Section("bad"));
    }

    /// <summary>The same numbers are the same text on a computer that writes 1.234,5.</summary>
    [Fact]
    public void What_is_written_does_not_depend_on_the_language_of_the_computer()
    {
        WorkbookResult[] results = [Result("invoice", 1.5), Result("survey", 97.25) with { Pages = [.. Enumerable.Range(1, 1200).Select(static page => new PageResult("S", page, page, page, 97.25, 1000, 0))] }];
        string expected = Written(results);

        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5", "or this says nothing");
            Written(results).ShouldBe(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>A table that was written and read again is no movement, or every run would report one.</summary>
    [Fact]
    public void A_published_table_read_again_is_the_same_table()
    {
        PublishedTable table = Table.Of(
            [Result("invoice", 33.3), Result("refused", 0.0) with { Pages = [], Refused = "Excel does not open it" }],
            new Dictionary<string, Seen>(),
            "2026-12-29",
            "a1cc8675");
        Table.Markdown(table, []).ShouldContain(" State of the source: `a1cc8675` ");
        string file = Path.Combine(_folder, "table.json");
        Store.Write(file, table);

        PublishedTable read = Store.Read<PublishedTable>(file)!;

        Movement.Of(read, table, whole: true)[^1].ShouldBe("No workbook differs from the published table.");
        Movement.Gone(read, table).ShouldBeEmpty();
        Movement.Gone(table, read).ShouldBeEmpty();
        JsonSerializer.Serialize(read, Store.Json).ShouldBe(JsonSerializer.Serialize(table, Store.Json));
    }

    /// <summary>
    /// The program that measures puts the two spellings of an accent together, as the harness does
    /// (FS-13 §3 step 5a). A switch for the whole repository turns that off, silently, in every program that
    /// does not say otherwise, and this suite says otherwise for itself: so it is the program's own setting
    /// that is read here.
    /// </summary>
    [Fact]
    public void Two_spellings_of_an_accent_are_one_word_in_the_program_too()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "real-workbooks.runtimeconfig.json")));

        settings.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties")
            .GetProperty("System.Globalization.Invariant").GetBoolean()
            .ShouldBeFalse("with it string.Normalize gives back what it got: a word Excel's PDF spells e + U+0301 and ours U+00E9 is one missing and one too many");
    }

    private static string Written(IReadOnlyList<WorkbookResult> results)
    {
        PublishedTable table = Table.Of(results, new Dictionary<string, Seen>(), "2026-12-29");
        PublishedTable before = Table.Of([.. results.Select(static result => result with { WordsMissing = 1234, Pages = [result.Pages[0] with { Likeness = 12.5 }] })], new Dictionary<string, Seen>(), "2026-12-28");
        return Table.Markdown(table, results)
            + JsonSerializer.Serialize(table, Store.Json)
            + string.Join('\n', Movement.Of(before, table, whole: true))
            + LookPage.Html(new Store("/store", "/store/out"), results, new Dictionary<string, Seen>(), "2026-12-29", whole: true);
    }

    private static (int Exit, string Output) Program(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "real-workbooks.dll"), .. arguments])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process process = Process.Start(start).ShouldNotBeNull();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.GetAwaiter().GetResult());
    }

    private Workbook Private(string name, string content)
    {
        string file = Path.Combine(_folder, name);
        File.WriteAllText(file, content);
        return new Workbook("P-01", Group.Private, "P-01", file, Store.Sha256(file), Census.Of(file));
    }

    private void Answer(Workbook workbook, string? failure) =>
        Store.Write(
            Workbooks.ExcelFiles(Store, workbook).Record,
            new ExcelRecord(workbook.Sha256, "16.0", "2026-12-29", "en-US", 1.0, failure, []));

    private static WorkbookResult Result(string id, double likeness) =>
        new(id, Group.Ours, id, 10, 0, null, 0, "1.0", "16.0", 0, 0, [new PageResult("S", 1, 1, 1, likeness, 0, 0)], new Difference(FirstDifference.Word, "a word"));

    private static Difference First(params (PageText? Excel, PageText? Ours)[] pages) =>
        FirstDifference.Of(
        [
            .. pages.Select(static (page, at) => new PageTexts(
                new PageResult("S", at + 1, page.Excel is null ? null : at + 1, page.Ours is null ? null : at + 1, 50.0, 0, 0),
                page.Excel,
                page.Ours)),
        ]).ShouldNotBeNull();

    private static PageText Words(params (string Text, double Left, double Baseline)[] words) =>
        new(1, 595, 842, [.. words.Select(static word => new NormalisedToken(
            1, (int)word.Baseline, word.Text, word.Left, word.Baseline, new RectPt(word.Left, word.Baseline - 8, 30, 10)))]);
}
