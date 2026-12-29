namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3.2: a word counts as there when a reader has it, not when the PDF only says so.
/// </summary>
public sealed class WordVisibilityTests
{
    private const int Letter = 10;
    private const int Gap = 2;

    // Four letters, ten pixels wide and high, on a page of 100 by 40 with one pixel to the point.
    private static readonly RectPt[] Boxes =
        [.. Enumerable.Range(0, 4).Select(at => new RectPt(10 + (at * (Letter + Gap)), 15, Letter, Letter))];

    [Fact]
    public void A_word_that_shows_on_both_pages_is_whole()
    {
        Sight(Page(), Page()).ShouldBe(WordSight.Whole);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void One_letter_gone_anywhere_in_it_is_a_word_cut_off(int gone)
    {
        // In the middle too: that is where two cells' text runs together in the document.
        Sight(Page(), Page(letter => letter == gone ? 0.0 : 1.0)).ShouldBe(WordSight.CutOff);
    }

    [Fact]
    public void Half_a_letter_is_damage_and_a_pixel_of_it_is_rounding()
    {
        Sight(Page(), Page(letter => letter == 3 ? 0.5 : 1.0)).ShouldBe(WordSight.CutOff);
        Sight(Page(), Page(letter => letter == 3 ? 0.9 : 1.0)).ShouldBe(WordSight.Whole);
    }

    [Fact]
    public void A_word_as_dark_as_what_is_behind_it_cannot_be_seen()
    {
        Sight(Page(), Page(paper: 0)).ShouldBe(WordSight.Unseen);
        Sight(Page(paper: 0, ink: 255), Page(paper: 0, ink: 255)).ShouldBe(WordSight.Whole, "white on black is read");
    }

    [Fact]
    public void A_cells_border_through_the_place_of_a_letter_is_not_the_letter()
    {
        RasterPage ours = Page(letter => letter == 3 ? 0.0 : 1.0, line: (int)Boxes[3].LeftPt + 4);

        Sight(Page(), ours).ShouldBe(WordSight.CutOff);
    }

    [Fact]
    public void A_word_excel_cuts_off_too_is_not_held_against_us()
    {
        Sight(Page(letter => letter == 3 ? 0.0 : 1.0), Page(letter => letter >= 2 ? 0.0 : 1.0))
            .ShouldBe(WordSight.Whole);
        Sight(Page(_ => 0.0), Page(_ => 0.0)).ShouldBe(WordSight.Whole);
    }

    [Fact]
    public void A_page_set_down_a_pixel_lower_has_lost_nothing()
    {
        Sight(Page(), Page(lower: 1)).ShouldBe(WordSight.Whole);
    }

    [Fact]
    public void A_letter_past_the_edge_of_the_paper_is_gone()
    {
        RectPt[] past = [.. Boxes.Select(box => box with { LeftPt = box.LeftPt + 70 })];

        WordVisibility.Compare(Page(), [Word(Boxes)], Page(), [Word(past)]).ShouldNotBe(WordSight.Whole);
    }

    [Fact]
    public void A_black_word_on_a_black_cell_is_missing_and_named()
    {
        MinimalPdfText[] text = [new("Total", 72, 100), new("42", 72, 140)];
        byte[] excel = Pdf(text);
        byte[] ours = Pdf(text, new MinimalPdfFill(60, 85, 200, 25, MinimalPdfColour.Black));

        FirstPageFacts facts = FirstPage.Measure(excel, ours);

        facts.WordsMissing.ShouldBe(1);
        facts.WordsExtra.ShouldBe(0);
        facts.Reason.ShouldBe(new FirstReason(FirstReasons.Word, "'Total' is on the page and cannot be seen"));
        FirstPage.Measure(ours, ours).WordsMissing.ShouldBe(0, "Excel does not show it either");
    }

    [Fact]
    public void A_word_cut_by_the_edge_is_missing_and_named()
    {
        FirstPageFacts facts = FirstPage.Measure(
            Pdf([new("Comment", 550, 100)]), Pdf([new("Comment", 585, 100)]));

        facts.WordsMissing.ShouldBe(1);
        facts.Reason.ShouldBe(new FirstReason(FirstReasons.Word, "'Comment' is cut off"));
    }

    private static WordSight Sight(RasterPage excel, RasterPage ours) =>
        WordVisibility.Compare(excel, [Word(Boxes)], ours, [Word(Boxes)]);

    private static NormalisedToken Word(RectPt[] letters) =>
        new(1, 0, "word", letters[0].LeftPt, 25, letters[0]) { Letters = new LetterBoxes(letters) };

    // Each letter is a block of ink, drawn from its left as far as the share says.
    private static RasterPage Page(
        Func<int, double>? share = null,
        byte paper = 255,
        byte ink = 0,
        int lower = 0,
        int line = -1)
    {
        const int Width = 100;
        const int Height = 40;
        byte[] rgb = new byte[Width * Height * 3];
        Array.Fill(rgb, paper);
        for (int at = 0; at < Boxes.Length; at++)
        {
            int columns = (int)(Letter * (share?.Invoke(at) ?? 1.0));
            for (int y = 0; y < Letter; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    Array.Fill(rgb, ink, ((((int)Boxes[at].TopPt + y + lower) * Width) + (int)Boxes[at].LeftPt + x) * 3, 3);
                }
            }
        }

        for (int y = 0; y < Height && line >= 0; y++)
        {
            Array.Fill(rgb, ink, ((y * Width) + line) * 3, 3);
        }

        return new RasterPage(Width, Height, Width, Height, rgb, PdfRaster.Luma(rgb));
    }

    private static byte[] Pdf(MinimalPdfText[] runs, params MinimalPdfFill[] fills) => MinimalPdf.Write(
        new MinimalPdfDocument(612, 792, [new MinimalPdfFont("F1", "Helvetica", [])], [new MinimalPdfPage(fills, runs)]));
}
