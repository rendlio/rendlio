using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>Two pages side by side, with what is written on them.</summary>
/// <param name="Result">The page as it was measured.</param>
/// <param name="Excel">What is written on Excel's, or null when Excel has no such page.</param>
/// <param name="Ours">What is written on ours, or null.</param>
internal sealed record PageTexts(PageResult Result, PageText? Excel, PageText? Ours);

/// <summary>
/// Finds the first place, in reading order, where our document leaves Excel's.
/// </summary>
/// <remarks>
/// The first and not the worst: a page goes wrong at one place and stays wrong after it. Columns that are too
/// narrow move every later word, bring another column onto the page and end the document a page early; what
/// is named is where that begins. It is a help for whoever looks at the pages, not a substitute.
/// </remarks>
internal static class FirstDifference
{
    internal const string NoDocument = "no document";

    internal const string Paper = "paper";

    internal const string Pages = "number of pages";

    internal const string Start = "start of the page";

    internal const string Columns = "columns";

    internal const string Rows = "rows";

    internal const string PageBreak = "page break";

    internal const string Word = "word";

    internal const string ExtraWord = "extra word";

    internal const string Drawing = "drawing";

    /// <summary>How far a word may stand from its place, in points, before that is named.</summary>
    internal const double Tolerance = 4.0;

    private const int LongestQuote = 40;

    internal static Difference? Of(IReadOnlyList<PageTexts> pages, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pages);

        PageTexts? first = pages.FirstOrDefault(static page => page.Result.Verdict != Verdict.Alike);
        if (first is null)
        {
            return null;
        }

        PageResult at = first.Result;
        string where = (at.Sheet is null ? string.Empty : "sheet '" + at.Sheet + "', ")
            + "page " + Number(at.Page) + ": ";
        Difference found = (first.Excel, first.Ours) switch
        {
            (null, _) => new Difference(Pages, "printed, and Excel does not print it"),
            (_, null) => new Difference(Pages, "not printed, and Excel prints it"),
            ({ } excel, { } ours) => PaperDifference(excel, ours)
                ?? WordDifference(excel, ours, pages, ct)
                ?? new Difference(Drawing, "the words are in place; fills, lines, pictures or charts are not"),
        };
        return found with { Text = where + found.Text };
    }

    private static Difference? PaperDifference(PageText excel, PageText ours) =>
        Math.Abs(excel.WidthPt - ours.WidthPt) <= 1.0 && Math.Abs(excel.HeightPt - ours.HeightPt) <= 1.0
            ? null
            : new Difference(Paper, "is " + Size(ours) + " pt, Excel's is " + Size(excel) + " pt");

    private static Difference? WordDifference(
        PageText excel,
        PageText ours,
        IReadOnlyList<PageTexts> pages,
        CancellationToken ct)
    {
        if (WordMatching.Pair(excel, ours, ct) is not { } words)
        {
            return null;
        }

        var partners = words.Pairs.ToDictionary(static pair => pair.Excel, static pair => pair.Ours);
        var absent = words.Missing.ToHashSet();
        for (int at = 0; at < excel.Tokens.Count; at++)
        {
            NormalisedToken word = excel.Tokens[at];
            if (!partners.TryGetValue(at, out int partner))
            {
                if (!absent.Contains(at))
                {
                    // The rest of a run of words that is only split differently.
                    continue;
                }

                return pages.Any(page => page.Ours is not null && page.Ours != ours && Holds(page.Ours, word.Text))
                    ? new Difference(PageBreak, Quote(word.Text) + " is on another page")
                    : new Difference(Word, Quote(word.Text) + Instead(at, partners, ours));
            }

            double across = ours.Tokens[partner].LeftPt - word.LeftPt;
            double down = ours.Tokens[partner].BaselineTopPt - word.BaselineTopPt;
            if (Math.Abs(across) > Tolerance || Math.Abs(down) > Tolerance)
            {
                string kind = at == 0 ? Start : Math.Abs(across) >= Math.Abs(down) ? Columns : Rows;
                return new Difference(kind, "from " + Quote(word.Text) + " on, words stand " + Distance(across, down));
            }
        }

        if (words.Extra.Count == 0)
        {
            return null;
        }

        string added = ours.Tokens[words.Extra[0]].Text;
        return pages.Any(page => page.Excel is not null && page.Excel != excel && Holds(page.Excel, added))
            ? new Difference(PageBreak, Quote(added) + " belongs on another page")
            : new Difference(ExtraWord, Quote(added) + " is printed, and Excel does not print it");
    }

    // What stands between the last word both sides have and the next one is what was printed instead.
    private static string Instead(int at, Dictionary<int, int> partners, PageText ours)
    {
        int next = at > 0 && partners.TryGetValue(at - 1, out int before) ? before + 1 : 0;
        return next >= ours.Tokens.Count || partners.ContainsValue(next)
            ? " is missing"
            : " reads " + Quote(ours.Tokens[next].Text);
    }

    private static bool Holds(PageText page, string text) =>
        page.Tokens.Any(token => string.Equals(token.Text, text, StringComparison.Ordinal));

    private static string Distance(double across, double down)
    {
        List<string> parts = [];
        if (Math.Abs(across) > Tolerance)
        {
            parts.Add(Points(across) + (across > 0.0 ? " too far right" : " too far left"));
        }

        if (Math.Abs(down) > Tolerance)
        {
            parts.Add(Points(down) + (down > 0.0 ? " too low" : " too high"));
        }

        return string.Join(" and ", parts);
    }

    private static string Quote(string word) =>
        "'" + (word.Length <= LongestQuote ? word : word[..LongestQuote] + "...") + "'";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Points(double distance) =>
        Math.Round(Math.Abs(distance), MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)
            + " pt";

    private static string Size(PageText page) =>
        page.WidthPt.ToString("0", CultureInfo.InvariantCulture) + " x "
            + page.HeightPt.ToString("0", CultureInfo.InvariantCulture);
}
