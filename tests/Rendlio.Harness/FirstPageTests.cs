namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3.2: page 1 against page 1. The likeness, the words, and the first reason two pages differ.
/// </summary>
public sealed class FirstPageTests
{
    private static readonly MinimalPdfText[] Rows =
    [
        new("Region", 72, 100), new("Amount", 200, 100),
        new("North", 72, 120), new("1,234.56", 200, 120),
        new("South", 72, 140), new("99.10", 200, 140),
    ];

    private static readonly double[] Offsets = [0.5, 2.0, 10.0, 60.0];

    [Fact]
    public void Excels_page_against_itself_is_100_and_gives_no_reason()
    {
        byte[] page = Pdf(Rows);

        FirstPageFacts facts = FirstPage.Measure(page, page);

        facts.ShouldBe(new FirstPageFacts(100.0, 1, 1, 0, 0, null));
    }

    [Fact]
    public void An_empty_sheet_is_0_however_white_excels_page_is()
    {
        // The page's mean SSIM against white paper is above 0.99 here, which is why it is not the number.
        FirstPageFacts facts = FirstPage.Measure(Pdf(new MinimalPdfText("1", 72, 100)), Pdf([]));

        facts.Likeness.ShouldBe(0.0);
        facts.WordsMissing.ShouldBe(1);
    }

    [Fact]
    public void The_further_a_page_is_off_the_less_it_is_alike()
    {
        double[] numbers = [.. Offsets.Select(off => Likeness(Rows, Moved(Rows, 0, off)))];

        numbers.ShouldBeInOrder(SortDirection.Descending);
        numbers[0].ShouldBeInRange(85.0, 99.9);
        numbers[^1].ShouldBeLessThan(25.0);
    }

    [Fact]
    public void Two_colours_of_one_brightness_are_not_alike()
    {
        // Both are 105 in the grey the rubric's SSIM is taken on.
        double likeness = FirstPage.Measure(
            Pdf([], new MinimalPdfFill(72, 72, 300, 200, new MinimalPdfColour(255, 49, 0))),
            Pdf([], new MinimalPdfFill(72, 72, 300, 200, new MinimalPdfColour(0, 179, 0)))).Likeness!.Value;

        likeness.ShouldBeLessThan(80.0);
    }

    /// <summary>
    /// Black on white is one picture in all three colours and is looked at once. A page with a colour beside one
    /// without any is not such a pair, whichever of the two it is and whichever colour.
    /// </summary>
    [Theory]
    [InlineData(0, 255, 255)]
    [InlineData(255, 0, 255)]
    [InlineData(255, 255, 0)]
    public void A_colour_that_only_one_page_has_is_seen(int red, int green, int blue)
    {
        byte[] white = Pdf([]);
        byte[] coloured = Pdf([], new MinimalPdfFill(72, 72, 300, 200, new MinimalPdfColour((byte)red, (byte)green, (byte)blue)));

        FirstPage.Measure(coloured, white).Likeness.ShouldBe(0.0);
        FirstPage.Measure(white, coloured).Likeness.ShouldBe(0.0);
    }

    [Fact]
    public void Looking_once_at_black_on_white_gives_the_number_of_looking_at_every_colour()
    {
        double once = PageLikeness.Compare(Blocks(0, tinted: false), Blocks(3, tinted: false));

        once.ShouldBeInRange(1.0, 99.0, "or the two say nothing about each other");
        PageLikeness.Compare(Blocks(0, tinted: true), Blocks(3, tinted: true)).ShouldBe(once);
    }

    [Fact]
    public void A_page_of_another_paper_says_so_before_anything_else()
    {
        FirstReason reason = Reason(Pdf(Rows), MinimalPdf.Write(Document(595, 842, [Page(Moved(Rows, 9, 9))])));

        reason.ShouldBe(new FirstReason(FirstReasons.Paper, "page 1 is 595 x 842 pt, Excel's is 612 x 792 pt"));
    }

    [Fact]
    public void A_page_that_begins_elsewhere_says_how_far()
    {
        Reason(Pdf(Rows), Pdf(Moved(Rows, -48, -30))).ShouldBe(new FirstReason(
            FirstReasons.Start, "the first word, 'Region', stands 30 pt too high and 48 pt too far left"));
        Reason(Pdf(Rows), Pdf(Moved(Rows, 6, 0))).ShouldBe(new FirstReason(
            FirstReasons.Columns, "the first word, 'Region', stands 6 pt too far right"));
    }

    [Fact]
    public void Columns_that_are_too_narrow_are_named_at_the_first_word_they_move()
    {
        MinimalPdfText[] narrow = [.. Rows.Select(run => run.LeftPt > 100 ? run with { LeftPt = 188 } : run)];

        Reason(Pdf(Rows), Pdf(narrow)).ShouldBe(new FirstReason(
            FirstReasons.Columns, "from 'Amount' on, words stand 12 pt too far left"));
    }

    [Fact]
    public void A_wrong_number_is_named_with_what_stands_in_its_place()
    {
        MinimalPdfText[] wrong = [.. Rows];
        wrong[3] = wrong[3] with { Text = "1,243.56" };

        FirstPageFacts facts = FirstPage.Measure(Pdf(Rows), Pdf(wrong));

        facts.Reason.ShouldBe(new FirstReason(FirstReasons.Word, "'1,234.56' reads '1,243.56'"));
        facts.WordsMissing.ShouldBe(1);
        facts.WordsExtra.ShouldBe(1);
    }

    [Fact]
    public void A_missing_word_is_missing_and_one_on_page_2_is_a_page_break()
    {
        byte[] excel = Pdf(Rows);

        Reason(excel, Pdf(Rows[..5])).ShouldBe(new FirstReason(FirstReasons.Word, "'99.10' is missing"));
        Reason(excel, MinimalPdf.Write(Document(612, 792, [Page(Rows[..5]), Page(Rows[5..])])))
            .ShouldBe(new FirstReason(FirstReasons.PageBreak, "'99.10' is on page 2, Excel prints it on page 1"));
    }

    [Fact]
    public void A_page_too_many_is_the_reason_only_when_page_1_is_right()
    {
        FirstPageFacts facts = FirstPage.Measure(
            Pdf(Rows), MinimalPdf.Write(Document(612, 792, [Page(Rows), Page([])])));

        facts.Likeness.ShouldBe(100.0);
        facts.Reason.ShouldBe(new FirstReason(FirstReasons.Pages, "prints 2 pages, Excel prints 1 page"));
    }

    [Fact]
    public void Where_the_words_name_no_reason_the_rubrics_worst_finding_does_and_a_minor_one_does_not()
    {
        var facts = new FirstPageFacts(80.0, 1, 1, 0, 0, null);

        FirstPage.Explain(facts, [new(FindingSeverity.Minor, FindingCodes.AntiAliasing, 1, "hairlines", null)])
            .Reason.ShouldBeNull();
        FirstPage.Explain(facts, [new(FindingSeverity.Major, FindingCodes.CfVisual, 1, "no bars", null)])
            .Reason.ShouldBe(new FirstReason(FirstReasons.Drawing, "M-CF-VISUAL: no bars"));
    }

    [Fact]
    public void Text_that_is_only_split_into_other_words_is_all_there()
    {
        PageText excel = Text(("Key", 50, 100), ("Not", 70, 100), ("Found", 90, 100), ("7", 200, 100));
        PageText ours = Text(("KeyNot", 50, 100), ("Found", 90, 100), ("7", 200, 100));

        WordPairs words = Pair(excel, ours);

        words.Missing.ShouldBeEmpty();
        words.Extra.ShouldBeEmpty();
        words.Pairs[0].ShouldBe(new WordPair(0, 2, 0, 1));
    }

    [Fact]
    public void A_word_that_changed_places_in_the_list_is_there_when_it_stands_where_its_neighbours_do()
    {
        // The page is 26 pt too high throughout, and one cell of the row stands 3 pt higher than the
        // other: enough to put it on a line of its own.
        PageText excel = Text(("area", 50, 100), ("Zip", 120, 101), ("Name", 50, 120));
        PageText ours = Text(("Zip", 120, 72), ("area", 50, 75), ("Name", 50, 94));

        Pair(excel, ours).Missing.ShouldBeEmpty();
    }

    [Fact]
    public void Two_numbers_that_changed_cells_are_not_there()
    {
        PageText excel = Text(("5", 50, 100), ("7", 98, 100));
        PageText ours = Text(("7", 50, 100), ("5", 98, 100));

        Pair(excel, ours).Missing.Count.ShouldBe(1);
    }

    [Fact]
    public void Counted_over_a_document_a_word_in_two_parts_is_neither_missing_nor_added()
    {
        Dictionary<string, int> missing = new() { ["Key"] = 2, ["Not"] = 1, ["Found"] = 1 };
        Dictionary<string, int> extra = new() { ["KeyNotFound"] = 2 };

        WordMatching.Reconcile(missing, extra);

        missing.ShouldBe(new Dictionary<string, int> { ["Key"] = 1, ["Not"] = 0, ["Found"] = 0 }, ignoreOrder: true);
        extra["KeyNotFound"].ShouldBe(1, "there were parts for one of them only");
    }

    // Rows of black blocks on white, a number of pixels to the right. One pixel in the corner that is hardly not white,
    // and another number in every colour, is enough for the page not to be black on white any more.
    private static RasterPage Blocks(int right, bool tinted)
    {
        const int Side = 800;
        byte[] rgb = new byte[Side * Side * 3];
        Array.Fill(rgb, (byte)255);
        for (int y = 100; y < 700; y++)
        {
            for (int x = 100; x < 600 && y % 40 < 12; x++)
            {
                if (x % 25 < 15)
                {
                    Array.Fill(rgb, (byte)0, ((y * Side) + x + right) * 3, 3);
                }
            }
        }

        if (tinted)
        {
            rgb[1] = 254;
            rgb[2] = 253;
        }

        return new RasterPage(Side, Side, Side, Side, rgb, PdfRaster.Luma(rgb));
    }

    private static double Likeness(MinimalPdfText[] excel, MinimalPdfText[] ours) =>
        FirstPage.Measure(Pdf(excel), Pdf(ours)).Likeness!.Value;

    private static FirstReason Reason(byte[] excel, byte[] ours) =>
        FirstPage.Measure(excel, ours).Reason.ShouldNotBeNull();

    private static WordPairs Pair(PageText excel, PageText ours) =>
        WordMatching.Pair(excel, ours).ShouldNotBeNull();

    private static PageText Text(params (string Word, double Left, double Baseline)[] words) => new(
        1,
        612,
        792,
        [
            .. words.Select((word, line) => new NormalisedToken(
                1, line, word.Word, word.Left, word.Baseline, new RectPt(word.Left, word.Baseline - 8, 10, 10))),
        ]);

    private static MinimalPdfText[] Moved(MinimalPdfText[] runs, double across, double down) =>
        [.. runs.Select(run => run with { LeftPt = run.LeftPt + across, BaselineTopPt = run.BaselineTopPt + down })];

    private static byte[] Pdf(params MinimalPdfText[] runs) =>
        MinimalPdf.Write(Document(612, 792, [Page(runs)]));

    private static byte[] Pdf(MinimalPdfText[] runs, params MinimalPdfFill[] fills) =>
        MinimalPdf.Write(Document(612, 792, [new MinimalPdfPage(fills, runs)]));

    private static MinimalPdfPage Page(MinimalPdfText[] runs) => MinimalPdfPage.OfText(runs);

    private static MinimalPdfDocument Document(double width, double height, IReadOnlyList<MinimalPdfPage> pages) =>
        new(width, height, [new MinimalPdfFont("F1", "Helvetica", [])], pages);
}
