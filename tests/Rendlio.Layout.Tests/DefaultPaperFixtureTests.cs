namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/default-paper</c> — FS-03 §5.1's sheets that name no paper, laid out as the file is
/// and under FS-10 §2's <c>--default-paper</c>.
/// </summary>
public sealed class DefaultPaperFixtureTests
{
    private const string Fixture = "LAY/default-paper";

    private static readonly (double, double) Letter = (612, 792);

    private static readonly (double, double) LetterLandscape = (792, 612);

    private static readonly (double, double) A4 = (595.28, 841.89);

    private static readonly (double, double) A4Landscape = (841.89, 595.28);

    private static readonly (double, double) Legal = (612, 1008);

    [Fact]
    public void Without_the_option_a_sheet_that_names_no_paper_is_on_Letter()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        // The sheets, in this order: NoPageSetup, NoCode, CodeZero, LetterSmall, A4Small, Legal.
        Papers(run).ShouldBe([Letter, LetterLandscape, Letter, Letter, A4, Legal]);
        run.LayoutWarnings.ShouldBeEmpty();
    }

    [Fact]
    public void With_the_option_it_is_on_A4_and_a_sheet_that_names_its_paper_keeps_it()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, On(DefaultPaper.A4));

        Papers(run).ShouldBe([A4, A4Landscape, A4, Letter, A4, Legal]);
        run.LayoutWarnings.ShouldBeEmpty();
    }

    [Fact]
    public void Asking_for_Letter_is_the_same_document_as_not_asking() =>
        LayoutEngineRun.Layout(Fixture, On(DefaultPaper.Letter)).Canonical
            .ShouldBe(LayoutEngineRun.Layout(Fixture).Canonical);

    [Theory]
    [InlineData(DefaultPaper.Letter, 4)]
    [InlineData(DefaultPaper.Legal, 2)]
    [InlineData(DefaultPaper.A4, 4)]
    [InlineData(DefaultPaper.A3, 2)]
    [InlineData(DefaultPaper.A5, 6)]
    public void The_pages_break_where_the_default_paper_ends(DefaultPaper paper, int pages)
    {
        // LAY/textbox-rich names no paper and prints thirteen columns of 60.36 pt over thirty-seven rows of 19.92 pt:
        // 784.68 x 737.04 pt. Less the margins, Letter holds 511.2 x 684 pt, Legal 511.2 x 900, A4 494.5 x 733.9,
        // A3 741.1 x 1082.6 and A5 318.7 x 487.3.
        LayoutEngineRunResult run = LayoutEngineRun.Layout("LAY/textbox-rich", On(paper));

        run.Result.Ir.Pages.Count.ShouldBe(pages);
        Papers(run).Distinct().Count().ShouldBe(1);
    }

    private static RenderOptions On(DefaultPaper paper)
    {
        RenderOptions options = LayoutEngineRun.Options;
        return new RenderOptions(
            options.Deterministic,
            options.ReferenceDateTime,
            options.Culture,
            options.InputFileName,
            defaultPaper: paper);
    }

    private static IEnumerable<(double, double)> Papers(LayoutEngineRunResult run) =>
        run.Result.Ir.Pages.Select(static page => (Math.Round(page.WidthPt, 2), Math.Round(page.HeightPt, 2)));
}
