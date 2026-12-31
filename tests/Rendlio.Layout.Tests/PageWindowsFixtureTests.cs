namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/page-windows</c>: the fills, the borders and the gridlines a page repeats, ends with and leaves
/// out under a text are those of Excel's own PDF export (FS-03 §7, §9.3 and §12 line 3).
/// </summary>
public sealed class PageWindowsFixtureTests
{
    private const string Fixture = "LAY/page-windows";

    private static readonly Lazy<ILookup<string, ExcelPages.Page>> Ours = new(static () => ExcelPages.Ours(Fixture));

    private static readonly Lazy<ILookup<string, ExcelPages.Page>> Excel = new(static () => ExcelPages.Excels(Fixture));

    [Theory]
    [InlineData("EndRow")]
    [InlineData("EndColumn")]
    [InlineData("EndArea")]
    [InlineData("StartArea")]
    [InlineData("EndTitleRow")]
    [InlineData("EndTitleColumn")]
    [InlineData("GridColumn")]
    [InlineData("GridRow")]
    [InlineData("Areas")]
    [InlineData("Band")]
    [InlineData("TextOver")]
    [InlineData("TurnedNoBorder")]
    [InlineData("TurnedTitleBare")]
    [InlineData("TurnedTitles")]
    [InlineData("TurnedArea")]
    [InlineData("TurnedSeam")]
    [InlineData("TurnedHiddenColumn")]
    [InlineData("TurnedHiddenRow")]
    [InlineData("SlantBefore")]
    [InlineData("SlantAfter")]
    [InlineData("SlantAfterTall")]
    public void Every_page_shows_the_fills_and_the_lines_that_Excels_shows(string sheet) =>
        ExcelPages.ShouldBeAlike(Ours.Value[sheet], Excel.Value[sheet], sheet);

    [Fact]
    public void Every_sheet_of_the_workbook_is_asked()
    {
        Ours.Value.Select(static pages => pages.Key).ShouldBe(Excel.Value.Select(static pages => pages.Key));
        Ours.Value.Count.ShouldBe(21);
    }
}
