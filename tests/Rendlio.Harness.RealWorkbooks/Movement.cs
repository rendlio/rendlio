using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>What a run says beside the published table, or beside an earlier run: before, after, and what moved it.</summary>
internal static class Movement
{
    /// <summary>What a run is held against when nothing else is asked for.</summary>
    internal const string Published = "the published table";

    /// <summary>A run of one's own, taken before a change.</summary>
    internal const string Earlier = "the earlier run";

    private const string Meant =
        "If that is meant, name it in the description of the change and in the commit's message, with the number before and after."
        + " The published table is written from main, not with the change.";

    private const string Follows =
        "This is main, and the published table follows from it: everything is measured anew, within the hour as a rule, and that table"
        + " says what fell. Red here is only what nobody lands on purpose: a workbook without a document, a page that is gone with its"
        + " words, a number that fell by more than one point, a workbook that was not measured.";

    /// <summary>What a number may fall by on main, in points of 100, and be a warning.</summary>
    private const double MostANumberMayFall = 1.0;

    /// <summary>
    /// What is worse than before, a line for each workbook. It is what makes a run with
    /// <c>--no-worse</c> red.
    /// </summary>
    /// <remarks>
    /// Page by page: one spoiled page among a thousand does not move the number of its workbook. A page may lose
    /// what nobody sees (<see cref="PageLikeness.Unseen"/>), a word may not be lost at all. A workbook that the
    /// table does not have, or that Excel does not print, cannot be worse than it.
    /// </remarks>
    /// <param name="before">The published table, or null when there is none yet.</param>
    /// <param name="now">What was measured.</param>
    /// <param name="everything">Whether that was meant to be everything in the store, and not some workbooks by name.</param>
    /// <returns>The lines, in the order of the table; none when nothing is worse.</returns>
    internal static IReadOnlyList<string> Worse(PublishedTable? before, PublishedTable now, bool everything)
    {
        ArgumentNullException.ThrowIfNull(now);
        if (before is null)
        {
            return [];
        }

        var old = before.Named
            .Where(static workbook => workbook.Likeness is not null)
            .ToDictionary(static workbook => workbook.Id, StringComparer.Ordinal);
        List<string> lines = [];
        foreach (PublishedWorkbook workbook in now.Named.Where(static workbook => workbook.Likeness is not null))
        {
            if (old.TryGetValue(workbook.Id, out PublishedWorkbook? was) && Losses(was, workbook) is { Count: > 0 } losses)
            {
                lines.Add(workbook.Id + ": " + string.Join(", ", losses));
            }
        }

        lines.AddRange(NotMeasured(before, now, everything));
        return lines;
    }

    /// <summary>What is lost, a line for each. It is what makes a run with <c>--floor</c> red, the run of a push to main.</summary>
    /// <remarks>
    /// On main the table is one landing behind, and <see cref="Worse"/> would call every small fall red until the table has
    /// followed. A run that is red for the table alone teaches everybody to look past it.
    /// </remarks>
    /// <param name="before">The published table, or null when there is none yet.</param>
    /// <param name="now">What was measured.</param>
    /// <param name="results">The same, page by page.</param>
    /// <param name="everything">Whether that was meant to be everything in the store, and not some workbooks by name.</param>
    /// <returns>The lines, in the order of the table; none when nothing is lost.</returns>
    internal static IReadOnlyList<string> Lost(PublishedTable? before, PublishedTable now, IReadOnlyList<WorkbookResult> results, bool everything)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(results);
        if (before is null)
        {
            return [];
        }

        var old = before.Named
            .Where(static workbook => workbook.Likeness is not null)
            .ToDictionary(static workbook => workbook.Id, StringComparer.Ordinal);
        List<string> lines = [];
        foreach (WorkbookResult result in results.Where(result => result.Refused is null && old.ContainsKey(result.Id)))
        {
            PublishedWorkbook was = old[result.Id];
            if (result.OurPages == 0 && was.OurPages > 0)
            {
                lines.Add(result.Id + ": no document any more");
            }
            else if (GoneWithTheirWords(was, result) is { Count: > 0 } gone)
            {
                lines.Add(result.Id + ": page " + gone[0].Page + " of '" + (gone[0].Sheet ?? Table.AllSheets) + "' is gone"
                    + (gone.Count > 1 ? " and " + (gone.Count - 1) + " more pages" : string.Empty)
                    + ", words missing " + was.WordsMissing + " -> " + result.WordsMissing);
            }
        }

        lines.AddRange(((Group[])[Group.Ours, Group.Corpus, Group.Hard])
            .Where(group => everything && Count(now, group) == Count(before, group) && Count(now, group) > 0
                && Math.Round(before.Groups[group].Likeness!.Value - now.Groups[group].Likeness!.Value, 1) > MostANumberMayFall)
            .Select(group => Table.Name(group) + ": " + Table.Number(before.Groups[group].Likeness) + " -> " + Table.Number(now.Groups[group].Likeness)));
        lines.AddRange(NotMeasured(before, now, everything));
        return lines;
    }

    // Nothing measured is nothing worse, and must not pass for that. A store may be without the public ones and
    // without the hard ones: then it has none of them.
    private static IEnumerable<string> NotMeasured(PublishedTable before, PublishedTable now, bool everything) =>
        ((Group[])[Group.Ours, Group.Corpus, Group.Hard])
            .Where(group => everything && Count(now, group) < Count(before, group) && (group == Group.Ours || Count(now, group) > 0))
            .Select(group => Table.Name(group) + ": " + Count(before, group) + " in the table, " + Count(now, group) + " now");

    /// <summary>
    /// The pages that stood beside Excel's in the table and stand nowhere now. One whose rows have only moved closer to the
    /// page before keeps its words in the document; a page is lost when at least half a page of words is in it no more. A
    /// page without a word, a picture or a chart, is lost when it is not there.
    /// </summary>
    private static List<PageResult> GoneWithTheirWords(PublishedWorkbook was, WorkbookResult now)
    {
        PageResult[] gone = [.. now.Pages.Where(page => page is { Excel: not null, Ours: null } && StoodThere(page))];
        PageResult[] written = [.. gone.Where(static page => page.WordsMissing > 0)];
        int words = written.Sum(static page => page.WordsMissing);
        bool lost = (now.WordsMissing - was.WordsMissing) * 2 * written.Length >= words;
        return [.. gone.Where(page => lost || page.WordsMissing == 0)];

        bool StoodThere(PageResult page) =>
            was.Pages.TryGetValue(page.Sheet ?? Table.AllSheets, out string? pages)
            && Likenesses(pages) is var before && page.Page <= before.Length && before[page.Page - 1] is not null;
    }

    /// <summary>What is worse, for whoever ran it.</summary>
    /// <param name="worse">The lines of <see cref="Worse"/>.</param>
    /// <param name="than">What it was held against.</param>
    /// <returns>Nothing when nothing is.</returns>
    internal static IReadOnlyList<string> Said(IReadOnlyList<string> worse, string than = Published)
    {
        ArgumentNullException.ThrowIfNull(worse);

        return worse.Count == 0
            ? []
            : ["Worse than " + than + ":", .. worse.Select(static line => "  " + line), Meant];
    }

    /// <summary>The same on main: what is lost, what is worse, and both once more for GitHub, which sets them beside the run.</summary>
    /// <param name="worse">The lines of <see cref="Worse"/>.</param>
    /// <param name="lost">The lines of <see cref="Lost"/>.</param>
    /// <param name="than">What it was held against.</param>
    /// <returns>Nothing when nothing is worse.</returns>
    internal static IReadOnlyList<string> SaidOnMain(IReadOnlyList<string> worse, IReadOnlyList<string> lost, string than = Published)
    {
        ArgumentNullException.ThrowIfNull(worse);
        ArgumentNullException.ThrowIfNull(lost);

        List<string> lines = [];
        if (lost.Count > 0)
        {
            lines.AddRange(["Lost on main:", .. lost.Select(static line => "  " + line), Beside("error", "Lost on main", lost)]);
        }

        if (worse.Count > 0)
        {
            lines.AddRange(
            [
                "Worse than " + than + ":", .. worse.Select(static line => "  " + line), Follows,
                Beside("warning", "Less like Excel than " + than + " says", [.. worse, Follows]),
            ]);
        }

        return lines;

        // GitHub's own form of a note beside a run: one line, in which a line break is %0A.
        static string Beside(string kind, string title, IReadOnlyList<string> said) =>
            "::" + kind + " title=" + title + "::" + string.Join('\n', said)
                .Replace("%", "%25", StringComparison.Ordinal)
                .Replace("\r", "%0D", StringComparison.Ordinal)
                .Replace("\n", "%0A", StringComparison.Ordinal);
    }

    /// <summary>The same as a page of Markdown: what is worse first, then the numbers and what moved.</summary>
    /// <param name="moved">The lines of <see cref="Of"/>.</param>
    /// <param name="worse">The lines of <see cref="Worse"/>.</param>
    /// <param name="than">What it was held against.</param>
    /// <param name="lost">The lines of <see cref="Lost"/> in a run of main, or null in any other.</param>
    /// <returns>The page.</returns>
    internal static string Markdown(IReadOnlyList<string> moved, IReadOnlyList<string> worse, string than = Published, IReadOnlyList<string>? lost = null)
    {
        ArgumentNullException.ThrowIfNull(moved);
        ArgumentNullException.ThrowIfNull(worse);

        return "## How alike the pages are to Excel's\n\n"
            + (lost is { Count: > 0 } ? "**Lost on main: " + lost.Count + ".**\n\n" + Block(lost) + "\n" : string.Empty)
            + (worse.Count == 0
                ? "No page is worse than in " + than + ".\n"
                : "**Worse than " + than + ": " + worse.Count + ".**\n\n" + Block(worse) + "\n" + (lost is null ? Meant : Follows) + "\n")
            + "\n" + Block(moved);

        // As it stands: the lines hold names of sheets, and Markdown would act on what is in them.
        static string Block(IEnumerable<string> lines) => "```text\n" + string.Join('\n', lines) + "\n```\n";
    }

    /// <summary>The lines a run ends with.</summary>
    /// <param name="before">The published table or an earlier run, or null when there is none yet.</param>
    /// <param name="now">What was measured.</param>
    /// <param name="whole">Whether that is everything. A part has no total.</param>
    /// <param name="than">Which of the two <paramref name="before"/> is.</param>
    /// <returns>The lines: the numbers, then every workbook that moved by its name, the greatest fall first.</returns>
    internal static IReadOnlyList<string> Of(PublishedTable? before, PublishedTable now, bool whole, string than = Published)
    {
        ArgumentNullException.ThrowIfNull(now);

        List<string> lines = [];
        if (whole)
        {
            Totals(lines, before, now, than);
        }

        if (before is null)
        {
            return lines;
        }

        var old = before.Named.ToDictionary(static workbook => workbook.Id, StringComparer.Ordinal);
        List<(PublishedWorkbook Was, PublishedWorkbook Is)> moved =
        [
            .. now.Named
                .Where(workbook => old.TryGetValue(workbook.Id, out PublishedWorkbook? was) && !IsSame(was, workbook))
                .Select(workbook => (old[workbook.Id], workbook))
                .OrderBy(static one => one.workbook.Likeness - one.Item1.Likeness)
                .ThenBy(static one => one.workbook.Id, StringComparer.Ordinal),
        ];
        lines.AddRange(moved.Where(static one => !HasSameNumbers(one.Was, one.Is)).Select(static one => Line(one.Was, one.Is)));
        string[] pages = [.. moved.Where(static one => HasSameNumbers(one.Was, one.Is)).Select(static one => one.Is.Id)];
        if (pages.Length > 0)
        {
            lines.Add("  moved   single pages of " + string.Join(", ", pages));
        }

        if (moved.Count == 0)
        {
            lines.Add(whole && Compared(before.Named).All(Compared(now.Named).Contains)
                ? "No workbook differs from " + than + "."
                : "None of those that were measured differs from " + than + ".");
        }

        return lines;
    }

    /// <summary>
    /// What the published table has and this run has not: workbooks by their names, groups that are only
    /// counted by how many they were.
    /// </summary>
    internal static IReadOnlyList<string> Gone(PublishedTable? before, PublishedTable now)
    {
        ArgumentNullException.ThrowIfNull(now);
        if (before is null)
        {
            return [];
        }

        return
        [
            .. Compared(before.Named).Except(Compared(now.Named), StringComparer.Ordinal),
            .. before.Groups
                .Where(group => !Workbook.IsPublic(group.Key) && group.Value.Workbooks > Count(now, group.Key))
                .Select(group => Table.Name(group.Key) + ": " + group.Value.Workbooks + " there, " + Count(now, group.Key) + " now"),
        ];
    }

    private static void Totals(List<string> lines, PublishedTable? before, PublishedTable now, string than)
    {
        (string[] missing, string[] added) = Others(before?.Workbooks, now.Workbooks);
        if (missing.Length > 0)
        {
            // A store without the public ones is one with ours only: 41 names would say less.
            lines.Add(Count(now, Group.Corpus) == 0 && Count(before!, Group.Corpus) == missing.Length
                ? "No total, because the public test workbooks were not measured now."
                : "No total, because these are in " + than + " and were not measured now: "
                    + string.Join(", ", missing));
        }
        else
        {
            if (added.Length > 0)
            {
                lines.Add("New, so that no number from before can be compared with: " + string.Join(", ", added));
            }

            GroupResult? then = added.Length > 0 ? null : before?.Together;
            lines.Add("Likeness " + Before(then?.Likeness) + Table.Number(now.Together.Likeness)
                + " over " + now.Together.Workbooks + " workbooks");
            lines.Add("Every page alike " + Before(then?.Alike) + now.Together.Alike
                + ", as many pages as Excel on every sheet " + Before(then?.SamePages) + now.Together.SamePages
                + ", every number and word there " + Before(then?.AllWords) + now.Together.AllWords);
        }

        HardOnes(lines, before, now, than);
        foreach ((Group group, GroupResult result) in now.Groups.Where(static group => group.Key != Group.Hard))
        {
            GroupResult? then = before?.Groups.GetValueOrDefault(group);
            if (result.Workbooks == 0 && then is null or { Workbooks: 0 })
            {
                continue;
            }

            lines.Add("  " + Table.Name(group) + ": " + (then is not null && then.Workbooks != result.Workbooks
                ? Table.Number(result.Likeness) + " over " + result.Workbooks + " (" + than + " has " + then.Workbooks + ")"
                : Before(then?.Likeness) + Table.Number(result.Likeness) + " over " + result.Workbooks));
        }
    }

    // The second number, beside the first and by the same rule: before and after over the same workbooks, or no before.
    private static void HardOnes(List<string> lines, PublishedTable? before, PublishedTable now, string than)
    {
        int then = before is null ? 0 : Count(before, Group.Hard);
        if (Count(now, Group.Hard) == 0)
        {
            if (then > 0)
            {
                lines.Add(Table.Name(Group.Hard) + ": not measured now (" + than + " has " + then + ")");
            }

            return;
        }

        GroupResult result = now.Groups[Group.Hard];
        (string[] missing, string[] added) = Others(before?.HardWorkbooks, now.HardWorkbooks);
        lines.Add(Table.Name(Group.Hard) + ": "
            + Before(missing.Length + added.Length == 0 ? before?.Groups.GetValueOrDefault(Group.Hard)?.Likeness : null)
            + Table.Number(result.Likeness) + " over " + result.Workbooks + " workbooks"
            + (missing.Length > 0 ? "; these are in " + than + " and were not measured now: " + string.Join(", ", missing) : string.Empty)
            + (added.Length > 0 ? "; new, so that no number from before can be compared with: " + string.Join(", ", added) : string.Empty));
    }

    // A mean before and a mean after say something only over the same workbooks: which ones are not in both.
    private static (string[] Missing, string[] Added) Others(IReadOnlyList<PublishedWorkbook>? before, IReadOnlyList<PublishedWorkbook>? now)
    {
        string[] then = [.. Compared(before ?? [])];
        string[] here = [.. Compared(now ?? [])];
        return before is null ? ([], []) : ([.. then.Except(here, StringComparer.Ordinal)], [.. here.Except(then, StringComparer.Ordinal)]);
    }

    // One that Excel does not print is in the table and in no number.
    private static IEnumerable<string> Compared(IEnumerable<PublishedWorkbook> workbooks) =>
        workbooks.Where(static workbook => workbook.Likeness is not null).Select(static workbook => workbook.Id);

    private static bool IsSame(PublishedWorkbook was, PublishedWorkbook now) =>
        HasSameNumbers(was, now)
        && was.Pages.Count == now.Pages.Count
        && was.Pages.All(sheet => now.Pages.TryGetValue(sheet.Key, out string? pages) && pages == sheet.Value);

    private static bool HasSameNumbers(PublishedWorkbook was, PublishedWorkbook now) =>
        was.Likeness == now.Likeness
        && was.ExcelPages == now.ExcelPages
        && was.OurPages == now.OurPages
        && was.WordsMissing == now.WordsMissing
        && was.WordsExtra == now.WordsExtra;

    // Better or worse goes by the likeness, and where that stands still by the pages and the words that are
    // wrong: 966 amounts with the wrong comma move no picture.
    private static string Line(PublishedWorkbook was, PublishedWorkbook now)
    {
        double by = Math.Round((now.Likeness ?? 0.0) - (was.Likeness ?? 0.0), 1);
        int wrong = Wrong(now) - Wrong(was);
        string kind = by > 0.0 || (by == 0.0 && wrong < 0) ? "better" : by < 0.0 || wrong > 0 ? "worse " : "moved ";
        List<string> parts = [Table.Number(was.Likeness) + " -> " + Table.Number(now.Likeness)];
        if (was.OurPages != now.OurPages || was.ExcelPages != now.ExcelPages)
        {
            parts.Add("pages " + was.OurPages + " -> " + now.OurPages + " (Excel " + now.ExcelPages + ")");
        }

        if (was.WordsMissing != now.WordsMissing)
        {
            parts.Add("words missing " + was.WordsMissing + " -> " + now.WordsMissing);
        }

        if (was.WordsExtra != now.WordsExtra)
        {
            parts.Add("words too many " + was.WordsExtra + " -> " + now.WordsExtra);
        }

        return "  " + kind + "  " + now.Id + "  " + string.Join(", ", parts);
    }

    private static List<string> Losses(PublishedWorkbook was, PublishedWorkbook now)
    {
        List<string> losses = [];
        if (was.Pages.Count == now.Pages.Count && was.Pages.Keys.All(now.Pages.ContainsKey))
        {
            (string Sheet, int Page, double Was, double? Is)[] pages =
                [.. was.Pages.SelectMany(sheet => Pages(sheet.Key, sheet.Value, now.Pages[sheet.Key]))];
            if (pages.Length > 0)
            {
                (string sheet, int page, double before, double? after) = pages.MaxBy(static page => page.Was - (page.Is ?? 0.0));
                losses.Add("page " + page + " of '" + sheet + "' " + Table.Number(before) + " -> "
                    + (after is null ? "missing" : Table.Number(after))
                    + (pages.Length > 1 ? " and " + (pages.Length - 1) + " more pages" : string.Empty));
            }
        }
        else if (PageLikeness.IsWorse(was.Likeness ?? 0.0, now.Likeness ?? 0.0))
        {
            // The pages could be told apart by sheet in one of the two and not in the other.
            losses.Add(Table.Number(was.Likeness) + " -> " + Table.Number(now.Likeness));
        }

        int unpaired = Unpaired(now);
        if (unpaired > Unpaired(was))
        {
            losses.Add("pages missing or too many " + Unpaired(was) + " -> " + unpaired);
        }

        int words = now.WordsMissing + now.WordsExtra;
        if (words > was.WordsMissing + was.WordsExtra)
        {
            losses.Add("words missing or too many " + (was.WordsMissing + was.WordsExtra) + " -> " + words);
        }

        return losses;
    }

    // The pages of one sheet that were beside Excel's in the table and are less alike now, or gone.
    private static IEnumerable<(string Sheet, int Page, double Was, double? Is)> Pages(string sheet, string was, string now)
    {
        double?[] before = Likenesses(was);
        double?[] after = Likenesses(now);
        for (int at = 0; at < before.Length; at++)
        {
            double? left = at < after.Length ? after[at] : null;
            if (before[at] is { } then && PageLikeness.IsWorse(then, left ?? 0.0))
            {
                yield return (sheet, at + 1, then, left);
            }
        }
    }

    private static double?[] Likenesses(string pages) =>
        [.. pages.Split(' ').Select(static page => page == "-" ? (double?)null : double.Parse(page, CultureInfo.InvariantCulture))];

    private static int Unpaired(PublishedWorkbook workbook) =>
        workbook.Pages.Values.Sum(static pages => pages.Split(' ').Count(static page => page == "-"));

    private static int Wrong(PublishedWorkbook workbook) =>
        Math.Abs(workbook.OurPages - workbook.ExcelPages) + workbook.WordsMissing + workbook.WordsExtra;

    private static int Count(PublishedTable table, Group group) => table.Groups.GetValueOrDefault(group)?.Workbooks ?? 0;

    private static string Before(double? value) => value is null ? string.Empty : Table.Number(value) + " -> ";

    private static string Before(int? value) =>
        value is null ? string.Empty : value.Value.ToString(CultureInfo.InvariantCulture) + " -> ";
}
