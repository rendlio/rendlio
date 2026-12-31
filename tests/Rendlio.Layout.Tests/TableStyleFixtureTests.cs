namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/STY/table-style-…</c>: what the style of its table gives a cell, its fill, its lines and its text, is
/// what Excel's own PDF export shows of the same workbook (FS-01 §6.9).
/// </summary>
public sealed class TableStyleFixtureTests
{
    /// <summary>
    /// How much a channel of a colour may differ: Excel tints a colour of the theme in whole numbers, and comes out up
    /// to this far beside FS-01 §6.7.2.
    /// </summary>
    private const int Tinted = 3;

    private static readonly Dictionary<string, Lazy<(ILookup<string, ExcelPages.Page> Ours, ILookup<string, ExcelPages.Page> Excels)>> Pages =
        new[]
            {
                "STY/table-style-parts",
                "STY/table-style-own",
                "STY/table-style-lines",
                "STY/table-style-built-in",
                "STY/table-style-normal",
                "STY/table-style-filled",
                "STY/table-style-first-font",
                "STY/table-style-no-theme",
            }
            .ToDictionary(
                static fixture => fixture,
                static fixture => new Lazy<(ILookup<string, ExcelPages.Page> Ours, ILookup<string, ExcelPages.Page> Excels)>(
                    () => (ExcelPages.Ours(fixture), ExcelPages.Excels(fixture))));

    /// <summary>Every sheet of the workbooks.</summary>
    public static TheoryData<string, string> Sheets
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string fixture in Pages.Keys)
            {
                foreach (IGrouping<string, ExcelPages.Page> sheet in ExcelPages.Excels(fixture))
                {
                    data.Add(fixture, sheet.Key);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_page_shows_the_fills_the_lines_and_the_texts_that_Excels_shows(string fixture, string sheet)
    {
        (ILookup<string, ExcelPages.Page> ours, ILookup<string, ExcelPages.Page> excels) = Pages[fixture].Value;

        // Of two lines that meet Excel draws the stronger one through, and this engine the upright one (FS-03 §9.3).
        // And the end of a thick line that reaches over the edge of its page is a speck of one pixel on Excel's next one.
        IEnumerable<ExcelPages.Page> clean = excels[sheet].Select(static page => page with
        {
            Painted = [.. page.Painted.Where(static rect => rect.Width > 1 || rect.Height > 20)],
        });
        ExcelPages.ShouldBeAlike(ours[sheet], clean, sheet, Tinted, corners: false);
        ExcelPages.TextsShouldBeAlike(ours[sheet], excels[sheet], sheet, Tinted);
    }

    [Fact]
    public void Every_sheet_of_the_workbooks_is_asked()
    {
        foreach ((string fixture, Lazy<(ILookup<string, ExcelPages.Page> Ours, ILookup<string, ExcelPages.Page> Excels)> pages) in Pages)
        {
            pages.Value.Ours.Select(static sheet => sheet.Key)
                .ShouldBe(pages.Value.Excels.Select(static sheet => sheet.Key), fixture);
        }
    }
}
