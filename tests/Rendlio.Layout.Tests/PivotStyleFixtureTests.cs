namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/STY/pivot-style-…</c> and <c>LAY/pivot-pages</c>: what the style of its pivot table gives a cell, its
/// fill, its lines and its text, where the labels of its items stand, where its pages end and which labels stand once
/// more at the head of the next one, is what Excel's own PDF export shows of the same workbook (FS-01 §6.11, FS-03 §6.7
/// and §8.11).
/// </summary>
public sealed class PivotStyleFixtureTests
{
    /// <summary>How much a channel of a colour may differ: Excel tints a colour of the theme in whole numbers.</summary>
    private const int Tinted = 3;

    /// <summary>
    /// The sheet with a hidden column where the columns of labels end and another where those of the grand totals begin: the
    /// line there is the one at the end of the part in its first row and the one within it in the others (FS-01 §6.11).
    /// </summary>
    private const string HiddenEnds = "HiddenEnds";

    /// <summary>In how many places the lines of that sheet are not Excel's, which begins the grand totals with two such rows.</summary>
    private const int HiddenEndsUnlike = 3;

    private static readonly Dictionary<string, Lazy<(ILookup<string, ExcelPages.Page> Ours, ILookup<string, ExcelPages.Page> Excels)>> Pages =
        new[] { "STY/pivot-style-parts", "STY/pivot-style-built-in", "STY/pivot-style-breaks", "LAY/pivot-pages" }.ToDictionary(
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
    public void Every_page_shows_the_fills_and_the_lines_that_Excels_shows(string fixture, string sheet)
    {
        (ILookup<string, ExcelPages.Page> ours, ILookup<string, ExcelPages.Page> excels) = Pages[fixture].Value;
        if (sheet == HiddenEnds)
        {
            ExcelPages.Unlike(ours[sheet].Single(), excels[sheet].Single()).ShouldBe(HiddenEndsUnlike);
            return;
        }

        // Of two lines that meet Excel draws the stronger one through, and this engine the upright one (FS-03 §9.3).
        ExcelPages.ShouldBeAlike(ours[sheet], excels[sheet], sheet, Tinted, corners: false);
    }

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_text_stands_where_Excels_does_and_looks_like_it(string fixture, string sheet)
    {
        (ILookup<string, ExcelPages.Page> ours, ILookup<string, ExcelPages.Page> excels) = Pages[fixture].Value;

        ExcelPages.TextsShouldBeAlike(ours[sheet], excels[sheet], sheet, Tinted);
    }
}
