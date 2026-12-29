using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>The first thing on page 1 that is not as Excel prints it.</summary>
/// <param name="Kind">One of <see cref="FirstReasons.All"/>, for counting.</param>
/// <param name="Text">The same in one sentence, with the word and the distance it is about.</param>
internal sealed record FirstReason(string Kind, string Text);

/// <summary>The kinds of <see cref="FirstReason"/>, in the order they are looked for.</summary>
internal static class FirstReasons
{
    /// <summary>The engine wrote no document where Excel prints one.</summary>
    internal const string NoDocument = "no document";

    /// <summary>The engine prints a workbook Excel prints nothing of.</summary>
    internal const string NothingInExcel = "nothing in Excel";

    /// <summary>Page 1 is another paper or lies the other way.</summary>
    internal const string Paper = "paper";

    /// <summary>The first word stands higher or lower, and the page with it.</summary>
    internal const string Start = "start";

    /// <summary>From some word on, which may be the first, the columns stand further left or right.</summary>
    internal const string Columns = "columns";

    /// <summary>From some word on, the rows stand higher or lower.</summary>
    internal const string Rows = "rows";

    /// <summary>A word or number of Excel's page 1 is on another page.</summary>
    internal const string PageBreak = "page break";

    /// <summary>A word or number is missing, cannot be seen whole, or reads differently.</summary>
    internal const string Word = "word";

    /// <summary>A word or number is printed that Excel does not print.</summary>
    internal const string ExtraWord = "extra word";

    /// <summary>Page 1 agrees in its words and their places; the number of pages does not.</summary>
    internal const string Pages = "pages";

    /// <summary>The words are right and in place; fills, lines, pictures or charts are not.</summary>
    internal const string Drawing = "drawing";

    /// <summary>Every kind, in the order they are looked for.</summary>
    internal static readonly string[] All =
    [
        NoDocument, NothingInExcel, Paper, Start, Columns, Rows, PageBreak, Word, ExtraWord, Pages, Drawing,
    ];
}

/// <summary>What a person sees who lays the two first pages side by side.</summary>
/// <param name="Likeness">0 to 100 (<see cref="PageLikeness"/>), or null when it could not be taken.</param>
/// <param name="ExcelPages">How many pages Excel prints.</param>
/// <param name="Pages">How many pages the engine prints.</param>
/// <param name="WordsMissing">
/// Words and numbers of Excel's document the engine's does not hold, and those of page 1 that it holds and
/// does not show (<see cref="WordVisibility"/>).
/// </param>
/// <param name="WordsExtra">Words and numbers of the engine's document Excel's does not hold.</param>
/// <param name="Reason">The first difference on page 1, or null when there is none to name.</param>
internal sealed record FirstPageFacts(
    double? Likeness,
    int ExcelPages,
    int Pages,
    int? WordsMissing,
    int? WordsExtra,
    FirstReason? Reason);

/// <summary>
/// Page 1 against page 1 (FS-13 §3.2): the likeness, the number of pages, the words, and the first
/// reason the two differ.
/// </summary>
/// <remarks>
/// <para>Measured from the two documents alone and beside steps 1 to 6, not inside them. Those stop
/// where RUBRIC tells them to: two documents of unequal length are not compared any further, and the
/// file would have no number and no reason but its length.</para>
/// <para><strong>The first reason is the first in reading order, not the worst.</strong> A page goes
/// wrong at one place and stays wrong after it: columns that are too narrow move every later word, put a
/// ninth column on the page and end the document a page early. Named is where it begins.</para>
/// </remarks>
internal static class FirstPage
{
    /// <summary>
    /// How far a word may stand from its place before that is named, in points: RUBRIC M1's own limit.
    /// </summary>
    internal const double Tolerance = 4.0;

    private const int LongestQuote = 40;

    /// <summary>Measures one pair of documents.</summary>
    /// <param name="excelPdf">Excel's document, of at least one page.</param>
    /// <param name="ourPdf">The engine's document.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The facts.</returns>
    /// <exception cref="ArgumentNullException">Either document is null.</exception>
    internal static FirstPageFacts Measure(byte[] excelPdf, byte[] ourPdf, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(excelPdf);
        ArgumentNullException.ThrowIfNull(ourPdf);

        int excelPages = PdfRaster.PageCount(excelPdf) ?? 0;
        int ourPages = PdfRaster.PageCount(ourPdf) ?? 0;

        RasterPage? excel = PdfRaster.First(excelPdf, ct);
        RasterPage? ours = PdfRaster.First(ourPdf, ct);
        double? likeness = excel is null || ours is null ? null : PageLikeness.Compare(excel, ours, ct);

        DocumentText excelText = TextLayer.Extract(excelPdf, ct);
        DocumentText ourText = TextLayer.Extract(ourPdf, ct);

        int? missing = null;
        int? extra = null;
        WordPairs? words = null;
        Dictionary<int, WordSight> damaged = [];
        if (excelText.Unreadable is null && ourText.Unreadable is null)
        {
            (missing, extra) = Compare(excelText, ourText);
            if (excel is not null && ours is not null && excelText.Pages.Count > 0 && ourText.Pages.Count > 0)
            {
                words = WordMatching.Pair(excelText.Pages[0], ourText.Pages[0], ct);
                damaged = Damaged(excel, excelText.Pages[0], ours, ourText.Pages[0], words);
                missing += damaged.Count;
            }
        }

        FirstReason? reason = excel is null || ours is null
            ? null
            : PaperReason(excel, ours)
                ?? (words is null ? null : WordReason(excelText, ourText, words, damaged))
                ?? PagesReason(excelPages, ourPages);

        return new FirstPageFacts(likeness, excelPages, ourPages, missing, extra, reason);
    }

    /// <summary>The facts of a workbook Excel prints and the engine wrote no document for.</summary>
    /// <param name="excelPages">How many pages Excel prints.</param>
    /// <param name="exitCode">The engine's exit code.</param>
    /// <param name="nothingToPrint">Whether the engine read the workbook and found nothing to print.</param>
    /// <returns>The facts: a likeness of 0, because there is no page.</returns>
    internal static FirstPageFacts NoDocument(int excelPages, int exitCode, bool nothingToPrint) =>
        new(
            0.0,
            excelPages,
            0,
            null,
            null,
            new FirstReason(
                FirstReasons.NoDocument,
                nothingToPrint
                    ? "found nothing to print, Excel prints " + Count(excelPages)
                    : "ended with exit code " + exitCode.ToString(CultureInfo.InvariantCulture)
                        + " and wrote no document"));

    /// <summary>The facts of a workbook Excel prints nothing of and the engine prints.</summary>
    /// <param name="ourPages">How many pages the engine prints.</param>
    /// <returns>The facts: a likeness of 0, because there is no page to be like.</returns>
    internal static FirstPageFacts NothingInExcel(int ourPages) =>
        new(
            0.0,
            0,
            ourPages,
            null,
            null,
            new FirstReason(FirstReasons.NothingInExcel, "prints " + Count(ourPages) + ", Excel prints nothing"));

    /// <summary>
    /// The facts, with a finding of the rubric's for a reason where the words named none.
    /// </summary>
    /// <param name="facts">The facts.</param>
    /// <param name="worst">The file's findings, worst first.</param>
    /// <returns>The facts, unchanged when they already name a reason or there is nothing to name.</returns>
    /// <remarks>
    /// MINOR findings are the differences RUBRIC §3.3 lets every file have, so they are not a reason.
    /// </remarks>
    internal static FirstPageFacts Explain(FirstPageFacts facts, IReadOnlyList<ScoreFinding> worst)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(worst);

        ScoreFinding? first = facts.Reason is null
            ? worst.FirstOrDefault(static finding => finding.Severity != FindingSeverity.Minor)
            : null;

        return first is null
            ? facts
            : facts with { Reason = new FirstReason(Kind(first.Code), first.Code + ": " + first.Detail) };
    }

    private static string Kind(string code) => code switch
    {
        FindingCodes.RenderFail => FirstReasons.NoDocument,
        FindingCodes.PageCount or FindingCodes.SheetPageCount => FirstReasons.Pages,
        FindingCodes.PageBreak => FirstReasons.PageBreak,
        FindingCodes.TextNum or FindingCodes.TextMissing or FindingCodes.Garbled => FirstReasons.Word,
        FindingCodes.TextExtra => FirstReasons.ExtraWord,
        FindingCodes.RowFlow or FindingCodes.FontLines => FirstReasons.Rows,
        FindingCodes.EdgeDrift => FirstReasons.Columns,
        _ => FirstReasons.Drawing,
    };

    private static FirstReason? PaperReason(RasterPage excel, RasterPage ours) =>
        Math.Abs(excel.WidthPt - ours.WidthPt) <= 1.0 && Math.Abs(excel.HeightPt - ours.HeightPt) <= 1.0
            ? null
            : new FirstReason(
                FirstReasons.Paper,
                "page 1 is " + Size(ours) + " pt, Excel's is " + Size(excel) + " pt");

    private static FirstReason? PagesReason(int excel, int ours) =>
        excel == ours
            ? null
            : new FirstReason(FirstReasons.Pages, "prints " + Count(ours) + ", Excel prints " + Count(excel));

    // The pairs of page 1 whose text is not all to be seen on ours, by Excel's first word.
    private static Dictionary<int, WordSight> Damaged(
        RasterPage excelPage,
        PageText excel,
        RasterPage ourPage,
        PageText ours,
        WordPairs? words) =>
        (words?.Pairs ?? [])
            .Select(pair => (pair.Excel, Sight: WordVisibility.Compare(
                excelPage,
                excel.Tokens.Skip(pair.Excel).Take(pair.ExcelWords),
                ourPage,
                ours.Tokens.Skip(pair.Ours).Take(pair.OurWords))))
            .Where(static pair => pair.Sight != WordSight.Whole)
            .ToDictionary(static pair => pair.Excel, static pair => pair.Sight);

    private static FirstReason? WordReason(
        DocumentText excel,
        DocumentText ours,
        WordPairs words,
        Dictionary<int, WordSight> damaged)
    {
        PageText left = excel.Pages[0];
        PageText right = ours.Pages[0];
        var pairs = words.Pairs.ToDictionary(static pair => pair.Excel, static pair => pair.Ours);
        var absent = words.Missing.ToHashSet();
        bool started = false;
        for (int at = 0; at < left.Tokens.Count; at++)
        {
            NormalisedToken word = left.Tokens[at];
            if (!pairs.TryGetValue(at, out int partner))
            {
                if (absent.Contains(at))
                {
                    return Missing(word, at, pairs, right, ours);
                }

                // The rest of a run that is only split into words differently.
                continue;
            }

            if (damaged.TryGetValue(at, out WordSight sight))
            {
                return new FirstReason(
                    FirstReasons.Word,
                    Quote(word.Text) + (sight == WordSight.CutOff ? " is cut off" : " is on the page and cannot be seen"));
            }

            double right0 = right.Tokens[partner].LeftPt - word.LeftPt;
            double down = right.Tokens[partner].BaselineTopPt - word.BaselineTopPt;
            if (Math.Abs(right0) > Tolerance || Math.Abs(down) > Tolerance)
            {
                return Moved(word, right0, down, started);
            }

            started = true;
        }

        if (words.Extra.Count == 0)
        {
            return null;
        }

        NormalisedToken added = right.Tokens[words.Extra[0]];
        return OnLaterPage(added.Text, excel) is { } page
            ? new FirstReason(
                FirstReasons.PageBreak,
                Quote(added.Text) + " is on page 1, Excel prints it on page " + page)
            : new FirstReason(FirstReasons.ExtraWord, Quote(added.Text) + " is printed, Excel does not print it");
    }

    private static FirstReason Moved(NormalisedToken word, double across, double down, bool started)
    {
        string sideways = Math.Abs(across) <= Tolerance
            ? string.Empty
            : Points(across) + (across > 0.0 ? " too far right" : " too far left");
        string upright = Math.Abs(down) <= Tolerance
            ? string.Empty
            : Points(down) + (down > 0.0 ? " too low" : " too high");
        string where = sideways.Length > 0 && upright.Length > 0
            ? upright + " and " + sideways
            : sideways + upright;

        // A first word that is only too far left or right is a column's doing. One that is too high or too
        // low moves the whole page with it.
        string kind = sideways.Length > 0 && (upright.Length == 0 || (started && Math.Abs(across) >= Math.Abs(down)))
            ? FirstReasons.Columns
            : started ? FirstReasons.Rows : FirstReasons.Start;
        return new FirstReason(
            kind,
            started
                ? "from " + Quote(word.Text) + " on, words stand " + where
                : "the first word, " + Quote(word.Text) + ", stands " + where);
    }

    private static FirstReason Missing(
        NormalisedToken word,
        int at,
        Dictionary<int, int> pairs,
        PageText right,
        DocumentText ours)
    {
        if (OnLaterPage(word.Text, ours) is { } page)
        {
            return new FirstReason(
                FirstReasons.PageBreak,
                Quote(word.Text) + " is on page " + page + ", Excel prints it on page 1");
        }

        // What stands between the last word both sides have and the next one is what the engine printed
        // instead.
        int from = at > 0 && pairs.TryGetValue(at - 1, out int before) ? before + 1 : 0;
        bool taken = from >= right.Tokens.Count || pairs.ContainsValue(from);
        return new FirstReason(
            FirstReasons.Word,
            taken
                ? Quote(word.Text) + " is missing"
                : Quote(word.Text) + " reads " + Quote(right.Tokens[from].Text));
    }

    private static string? OnLaterPage(string text, DocumentText document)
    {
        for (int page = 1; page < document.Pages.Count; page++)
        {
            if (document.Pages[page].Texts.Contains(text, StringComparer.Ordinal))
            {
                return (page + 1).ToString(CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    private static (int Missing, int Extra) Compare(DocumentText excel, DocumentText ours)
    {
        var missing = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string word in excel.Pages.SelectMany(static page => page.Texts))
        {
            missing[word] = missing.GetValueOrDefault(word) + 1;
        }

        var extra = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string word in ours.Pages.SelectMany(static page => page.Texts))
        {
            int left = missing.GetValueOrDefault(word);
            if (left > 0)
            {
                missing[word] = left - 1;
            }
            else
            {
                extra[word] = extra.GetValueOrDefault(word) + 1;
            }
        }

        WordMatching.Reconcile(missing, extra);
        return (missing.Values.Sum(), extra.Values.Sum());
    }

    private static string Quote(string word) =>
        "'" + (word.Length <= LongestQuote ? word : word[..LongestQuote] + "...") + "'";

    private static string Count(int pages) =>
        pages.ToString(CultureInfo.InvariantCulture) + (pages == 1 ? " page" : " pages");

    private static string Points(double distance) =>
        Math.Round(Math.Abs(distance), MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)
            + " pt";

    private static string Size(RasterPage page) =>
        page.WidthPt.ToString("0", CultureInfo.InvariantCulture) + " x "
            + page.HeightPt.ToString("0", CultureInfo.InvariantCulture);
}
