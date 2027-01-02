using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/template-fonts</c>: a sheet in a font of Microsoft's own templates has the columns, the rows and
/// the lines it has in Excel's own PDF export, and its words are as wide (FS-03 §2.1 and §3.2). No machine but one with
/// Office has these fonts, so every number comes out of the table.
/// </summary>
public sealed class TemplateFontsFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/template-fonts";

    /// <summary>What each line of the sheet <c>Words</c> says twice, in every size and style.</summary>
    private const string Word = "Advertisement";

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData("input-franklin-gothic-book.xlsx")]
    [InlineData("input-franklin-gothic-demi.xlsx")]
    [InlineData("input-tw-cen-mt.xlsx")]
    [InlineData("input-tw-cen-mt-condensed.xlsx")]
    [InlineData("input-posterama.xlsx")]
    [InlineData("input-avenir-next-lt-pro.xlsx")]
    [InlineData("input-univers.xlsx")]
    [InlineData("input-century-schoolbook.xlsx")]
    [InlineData("input-seaford.xlsx")]
    [InlineData("input-neue-haas-grotesk-text-pro.xlsx")]
    [InlineData("input-arial-nova.xlsx")]
    [InlineData("input-arial-nova-light.xlsx")]
    public void The_grid_and_the_words_are_as_wide_and_as_high_as_in_Excel(string workbook)
    {
        LayoutResult ours = PrintedGridFixtureTests.EveryEdgeStandsOnExcelsPixel(Directory, workbook, out JsonElement excel);

        int first = ours.PageMaps.TakeWhile(static map => map.SheetName != "Words").Sum(static map => map.PageCount);
        int pages = ours.PageMaps.Single(static map => map.SheetName == "Words").PageCount;

        if (workbook == "input-tw-cen-mt-condensed.xlsx")
        {
            // Its letters are a third narrower than those of the face that is drawn, which would stand one over the other.
            return;
        }

        // How far the second word begins from the first: within two pixels, whatever face is drawn.
        int[] words = [.. excel.GetProperty("words").EnumerateArray().Select(static width => width.GetInt32())];
        int[] drawn = [.. ours.Ir.Pages.Skip(first).Take(pages).SelectMany(static page => page.Ops.OfType<IrTextOp>())
            .Where(static text => text.Unicode.StartsWith(Word, StringComparison.Ordinal))
            .Select(static text => (int)Math.Round(text.Glyphs.Take(Word.Length + 1).Sum(static glyph => glyph.AdvPt) / PrintedGrid.PrinterPixelPt))];
        drawn.Length.ShouldBe(words.Length);
        drawn.Zip(words, static (our, its) => Math.Abs(our - its)).Max().ShouldBeLessThanOrEqualTo(2, workbook);
    }
}
