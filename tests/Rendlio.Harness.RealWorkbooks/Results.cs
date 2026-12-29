namespace Rendlio.Harness.RealWorkbooks;

/// <summary>What one page is, beside Excel's.</summary>
internal enum Verdict
{
    /// <summary>A reader sees the same page, and no word or number differs.</summary>
    Alike,

    /// <summary>The same page with small differences.</summary>
    Close,

    /// <summary>Another page.</summary>
    Different,

    /// <summary>Excel prints this page and we do not.</summary>
    Missing,

    /// <summary>We print this page and Excel does not.</summary>
    Extra,
}

/// <summary>One page of the comparison.</summary>
/// <param name="Sheet">The sheet, or null when the pages could not be told apart by sheet.</param>
/// <param name="Page">Which page of the sheet, or of the document, from 1.</param>
/// <param name="Excel">The page of Excel's PDF, from 1, or null.</param>
/// <param name="Ours">The page of ours, from 1, or null.</param>
/// <param name="Likeness">0 to 100. A page that one side does not have is 0.</param>
/// <param name="WordsMissing">Words and numbers on Excel's page that are not on ours.</param>
/// <param name="WordsExtra">Words and numbers on ours that are not on Excel's.</param>
internal sealed record PageResult(
    string? Sheet,
    int Page,
    int? Excel,
    int? Ours,
    double Likeness,
    int WordsMissing,
    int WordsExtra)
{
    /// <summary>From here on two pages are alike.</summary>
    internal const double AlikeFrom = 90.0;

    /// <summary>From here on they are close.</summary>
    internal const double CloseFrom = 70.0;

    internal Verdict Verdict =>
        Ours is null ? Verdict.Missing
        : Excel is null ? Verdict.Extra
        : Likeness >= AlikeFrom && WordsMissing + WordsExtra == 0 ? Verdict.Alike
        : Likeness >= CloseFrom ? Verdict.Close
        : Verdict.Different;
}

/// <summary>The first thing that differs, as the program finds it.</summary>
/// <param name="Kind">One of <see cref="FirstDifference"/>'s kinds.</param>
/// <param name="Text">In a sentence, with the sheet, the page and the word.</param>
internal sealed record Difference(string Kind, string Text);

/// <summary>What a person named first who looked at both pages.</summary>
/// <param name="Reason">In a sentence.</param>
/// <param name="Area">The part of the engine it belongs to; one of <see cref="Areas.All"/>.</param>
/// <param name="Likeness">What the workbook's likeness was then.</param>
/// <param name="Pages">How many pages we printed then.</param>
/// <param name="WordsMissing">How many words were missing then.</param>
/// <param name="WordsExtra">How many were too many then.</param>
internal sealed record Seen(string Reason, string Area, double Likeness, int Pages, int WordsMissing, int WordsExtra)
{
    /// <summary>
    /// Whether the workbook has moved since, so that what somebody saw may be repaired: any page or word, or
    /// more than three points of likeness. A thousand wrong amounts that are right now move the likeness by
    /// less than a tenth, because each is a point or a comma.
    /// </summary>
    internal bool IsOutOfDate(WorkbookResult result) =>
        Math.Abs(result.Likeness - Likeness) > 3.0
        || result.OurPages != Pages
        || result.WordsMissing != WordsMissing
        || result.WordsExtra != WordsExtra;
}

/// <summary>The parts of the engine a difference can belong to.</summary>
internal static class Areas
{
    internal static readonly string[] All =
    [
        "column widths and row heights",
        "page breaks and page setup",
        "conditional formatting",
        "pictures",
        "charts",
        "shapes and controls",
        "table and pivot styles",
        "text in cells",
        "numbers and dates",
        "fonts",
        "cell formats",
        "reading the file",
        "limits",
    ];
}

/// <summary>One workbook of the comparison, measured.</summary>
/// <param name="Id">Its name.</param>
/// <param name="Group">Its group.</param>
/// <param name="Title">What it is called for a reader who may see it.</param>
/// <param name="Cells">Its filled cells.</param>
/// <param name="Formulas">Its formulas.</param>
/// <param name="Refused">Why there is nothing to compare with, or null: Excel does not print it.</param>
/// <param name="ExitCode">What our program ended with.</param>
/// <param name="Engine">Its version.</param>
/// <param name="Excel">Excel's.</param>
/// <param name="WordsMissing">Words and numbers in Excel's document that are nowhere in ours.</param>
/// <param name="WordsExtra">Words and numbers in our document that are nowhere in Excel's.</param>
/// <param name="Pages">Every page.</param>
/// <param name="First">The first difference, or null when every page is alike.</param>
internal sealed record WorkbookResult(
    string Id,
    Group Group,
    string Title,
    int Cells,
    int Formulas,
    string? Refused,
    int ExitCode,
    string Engine,
    string Excel,
    int WordsMissing,
    int WordsExtra,
    IReadOnlyList<PageResult> Pages,
    Difference? First)
{
    internal int ExcelPages => Pages.Count(static page => page.Excel is not null);

    internal int OurPages => Pages.Count(static page => page.Ours is not null);

    /// <summary>The number of the workbook: the mean over all of its pages, also those one side lacks.</summary>
    internal double Likeness => Pages.Count == 0
        ? 0.0
        : Math.Round(Pages.Average(static page => page.Likeness), 1, MidpointRounding.AwayFromZero);

    internal bool SamePages => Pages.All(static page => page is { Excel: not null, Ours: not null });

    internal bool AllWords => WordsMissing == 0 && WordsExtra == 0;

    internal bool IsAlike => Pages.Count > 0 && Pages.All(static page => page.Verdict == Verdict.Alike);
}

/// <summary>One group, counted.</summary>
internal sealed record GroupResult(
    int Workbooks,
    double? Likeness,
    int Alike,
    int SamePages,
    int AllWords,
    int Pages,
    int PagesAlike,
    int PagesClose,
    int PagesDifferent,
    int PagesMissing,
    int PagesExtra)
{
    internal static GroupResult Of(IEnumerable<WorkbookResult> results)
    {
        List<WorkbookResult> compared = [.. results.Where(static result => result.Refused is null)];
        List<PageResult> pages = [.. compared.SelectMany(static result => result.Pages)];

        return new GroupResult(
            compared.Count,
            compared.Count == 0
                ? null
                : Math.Round(compared.Average(static result => result.Likeness), 1, MidpointRounding.AwayFromZero),
            compared.Count(static result => result.IsAlike),
            compared.Count(static result => result.SamePages),
            compared.Count(static result => result.AllWords),
            pages.Count,
            pages.Count(static page => page.Verdict == Verdict.Alike),
            pages.Count(static page => page.Verdict == Verdict.Close),
            pages.Count(static page => page.Verdict == Verdict.Different),
            pages.Count(static page => page.Verdict == Verdict.Missing),
            pages.Count(static page => page.Verdict == Verdict.Extra));
    }
}
