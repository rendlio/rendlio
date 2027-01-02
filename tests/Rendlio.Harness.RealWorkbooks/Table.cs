using System.Globalization;
using System.Text;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>One workbook as it may be published.</summary>
/// <param name="Id">Its name.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Likeness">Its number, or null when Excel does not print it.</param>
/// <param name="ExcelPages">Excel's pages.</param>
/// <param name="OurPages">Ours.</param>
/// <param name="WordsMissing">Words and numbers that are nowhere in our document.</param>
/// <param name="WordsExtra">Words and numbers that are nowhere in Excel's.</param>
/// <param name="First">The first difference: what a person named, or what the program found.</param>
/// <param name="Area">The part of the engine it belongs to, when a person named it.</param>
/// <param name="Refused">Why Excel does not print it.</param>
/// <param name="Pages">Per sheet, the likeness of its pages in their order; a page one side lacks is a dash.</param>
internal sealed record PublishedWorkbook(
    string Id,
    string Title,
    double? Likeness,
    int ExcelPages,
    int OurPages,
    int WordsMissing,
    int WordsExtra,
    string? First,
    string? Area,
    string? Refused,
    IReadOnlyDictionary<string, string> Pages);

/// <summary>What <c>data/benchmarks/real-files.json</c> holds.</summary>
/// <param name="Day">When it was measured.</param>
/// <param name="Engine">The version of our program.</param>
/// <param name="Excel">The version of Excel.</param>
/// <param name="State">The content of main it was measured on, as <c>MainState</c> numbers it, or null.</param>
/// <param name="Together">The first number: the workbooks that everybody may have, without the hard ones.</param>
/// <param name="Groups">Each group by itself, the ones that are only counted too. The second number is the hard ones'.</param>
/// <param name="Workbooks">The workbooks the first number is made of, by name.</param>
/// <param name="HardWorkbooks">The hard ones by name, or null where none was measured.</param>
internal sealed record PublishedTable(
    string Day,
    string Engine,
    string Excel,
    string? State,
    GroupResult Together,
    IReadOnlyDictionary<Group, GroupResult> Groups,
    IReadOnlyList<PublishedWorkbook> Workbooks,
    IReadOnlyList<PublishedWorkbook>? HardWorkbooks = null)
{
    /// <summary>Every workbook that may be named, of both numbers. Not a field of the file.</summary>
    internal IEnumerable<PublishedWorkbook> Named => [.. Workbooks, .. HardWorkbooks ?? []];
}

/// <summary>
/// The table everybody may read. What belongs to somebody else is a count in it: no name, no word, no reason.
/// </summary>
internal static class Table
{
    /// <summary>The table for programs: in <c>data/benchmarks</c>, and in the folder of every run.</summary>
    internal const string JsonFile = "real-files.json";

    /// <summary>What stands for the sheet where the pages could not be told apart by sheet.</summary>
    internal const string AllSheets = "all sheets";

    internal static PublishedTable Of(
        IReadOnlyList<WorkbookResult> results,
        IReadOnlyDictionary<string, Seen> seen,
        string day,
        string? state = null)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(seen);
        PublishedWorkbook[] hard = Rows(static group => group == Group.Hard);

        return new PublishedTable(
            day,
            string.Join(", ", results.Select(static result => result.Engine).Where(static engine => engine.Length > 0).Distinct(StringComparer.Ordinal)),
            string.Join(", ", results.Select(static result => result.Excel).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)),
            state,
            GroupResult.Of(results.Where(static result => Workbook.MakesTheNumber(result.Group))),
            Enum.GetValues<Group>().ToDictionary(
                static group => group,
                group => GroupResult.Of(results.Where(result => result.Group == group))),
            Rows(Workbook.MakesTheNumber),
            hard.Length == 0 ? null : hard);

        PublishedWorkbook[] Rows(Func<Group, bool> isMeant) =>
            [.. results.Where(result => isMeant(result.Group)).Select(result => Publish(result, seen.GetValueOrDefault(result.Id)))];
    }

    /// <summary>The first difference as it is written into a table: a person's word before the program's.</summary>
    internal static string? First(WorkbookResult result, Seen? seen) =>
        result.First is null ? null
        : seen is null ? result.First.Text
        : seen.IsOutOfDate(result) ? seen.Reason + " (seen at " + Number(seen.Likeness) + ", look again)"
        : seen.Reason;

    private static PublishedWorkbook Publish(WorkbookResult result, Seen? seen) =>
        new(
            result.Id,
            result.Title,
            result.Refused is null ? result.Likeness : null,
            result.ExcelPages,
            result.OurPages,
            result.WordsMissing,
            result.WordsExtra,
            First(result, seen),
            result.First is null ? null : seen?.Area,
            result.Refused,
            result.Pages
                .GroupBy(static page => page.Sheet ?? AllSheets, StringComparer.Ordinal)
                .ToDictionary(
                    static sheet => sheet.Key,
                    static sheet => string.Join(' ', sheet.Select(static page =>
                        page is { Excel: not null, Ours: not null } ? Number(page.Likeness) : "-")),
                    StringComparer.Ordinal));

    internal static string Markdown(PublishedTable table, IReadOnlyList<WorkbookResult> results)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(results);

        var text = new StringBuilder();
        Line(text, "# Real workbooks: every page against Excel's page");
        Line(text);
        Line(text, "<!-- Written by tools/real-workbooks/run.ps1 -Publish. Never edited by hand. -->");
        Line(text);
        Line(text, "**" + Number(table.Together.Likeness) + " of 100.** That is how alike the pages of "
            + table.Together.Workbooks + " real workbooks are to the pages Excel prints of them: the mean over the workbooks of"
            + " the mean over all pages of each. Excel's own page against itself is 100, an empty sheet is 0, and a page"
            + " that only one side prints is 0.");
        Line(text);
        GroupResult hard = table.Groups.GetValueOrDefault(Group.Hard) ?? GroupResult.Of([]);
        if (hard.Workbooks > 0)
        {
            Line(text, "**The hard ones: " + Number(hard.Likeness) + " of 100**, over " + hard.Workbooks + " more workbooks of our own, each made to"
                + " bring many of Excel's rarer sides together. They are measured in the same way, have this number to themselves and are"
                + " in no other, so that the first one can be compared with every earlier one.");
            Line(text);
        }

        Line(text, "Measured on " + table.Day + " with Rendlio Sheets " + table.Engine + " and Excel " + table.Excel
            + ", with the fonts the program brings along and without its formula library, so what a rule with a formula paints is"
            + " missing here."
            + (table.State is null ? string.Empty : " State of the source: `" + table.State + "` ([what that is](schema.md#the-state)).")
            + " How it is measured, and how to repeat it:"
            + " [`tools/real-workbooks`](../../tools/real-workbooks/README.md).");
        Line(text);
        // Excel's side was made anew that day. Both pairs of numbers are measured, one state of the source against each of the two.
        Line(text, "Since 2 January 2027 each of Excel's pages here was printed by an Excel that had just started, because what an Excel has"
            + " opened before can change where it divides a line. The same state of the source came to 95.6 against the older prints and to"
            + " 95.6 against these" + (hard.Workbooks > 0 ? "; the hard workbooks to 88.7 and 88.9." : "."));
        Line(text);
        Totals(text, table, Workbook.MakesTheNumber);
        Line(text);
        Line(text, "Alike: " + Number(PageResult.AlikeFrom) + " or more and every word and number on the page. Close: "
            + Number(PageResult.CloseFrom) + " or more. Missing: Excel prints the page and we do not. Too many: the other way round."
            + " A word is there when the text of the PDF holds it, also when it is cut off on the page. Text that is"
            + " turned is in no count of words, on either side. Of both, only the likeness knows.");
        if (table.Groups.Any(static group => !Workbook.IsPublic(group.Key) && group.Value.Workbooks > 0))
        {
            Line(text);
            Line(text, "## Beside them, only counted");
            Line(text);
            Line(text, "Excel's templates belong to Microsoft, and private workbooks to their owners. They are measured in the"
                + " same way, each group by itself, and are in no other number on this page.");
            Line(text);
            Totals(text, table, static group => !Workbook.IsPublic(group));
        }

        Line(text);
        Line(text, "## Where the first difference belongs");
        Line(text);
        Line(text, "What a person names first who looks at both pages, counted over the workbooks of the first number.");
        Line(text);
        Line(text, "| Part | Workbooks |");
        Line(text, "|---|--:|");
        foreach (IGrouping<string, PublishedWorkbook> area in table.Workbooks
            .Where(static workbook => workbook.First is not null)
            .GroupBy(static workbook => workbook.Area ?? "nobody has looked yet", StringComparer.Ordinal)
            .OrderByDescending(static area => area.Count())
            .ThenBy(static area => area.Key, StringComparer.Ordinal))
        {
            Line(text, "| " + area.Key + " | " + area.Count() + " |");
        }

        foreach ((Group group, string heading) in ((Group, string)[])
            [(Group.Ours, "Our own workbooks"), (Group.Corpus, "The public test workbooks with something on them"), (Group.Hard, "The hard workbooks")])
        {
            HashSet<string> ids = [.. results.Where(result => result.Group == group).Select(static result => result.Id)];
            if (group == Group.Hard && ids.Count == 0)
            {
                continue;
            }

            List<PublishedWorkbook> workbooks =
            [
                .. table.Named.Where(workbook => workbook.Likeness is not null && ids.Contains(workbook.Id))
                    .OrderBy(static workbook => workbook.Likeness)
                    .ThenBy(static workbook => workbook.Id, StringComparer.Ordinal),
            ];
            Line(text);
            Line(text, "## " + heading + ", worst first");
            Line(text);
            Line(text, "| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |");
            Line(text, "|---|--:|--:|--:|---|");
            foreach (PublishedWorkbook workbook in workbooks)
            {
                Line(text, "| " + (workbook.Title == workbook.Id ? "`" + workbook.Id + "`" : "`" + workbook.Id + "` " + Cell(workbook.Title))
                    + " | " + Number(workbook.Likeness)
                    + " | " + workbook.ExcelPages + ", " + workbook.OurPages
                    + " | " + workbook.WordsMissing + ", " + workbook.WordsExtra
                    + " | " + Cell(workbook.First ?? "nothing") + " |");
            }
        }

        List<PublishedWorkbook> refused = [.. table.Named.Where(static workbook => workbook.Refused is not null)];
        if (refused.Count > 0)
        {
            Line(text);
            Line(text, "## Left out");
            Line(text);
            Line(text, "They belong here by their size, and Excel does not print them.");
            Line(text);
            foreach (PublishedWorkbook workbook in refused)
            {
                Line(text, "- `" + workbook.Id + "` " + workbook.Title + ": " + workbook.Refused);
            }
        }

        Line(text);
        Line(text, "## Every page");
        Line(text);
        Line(text, "Sheet by sheet, with the likeness of its pages; following pages of one kind are one entry.");
        foreach (WorkbookResult result in results.Where(static result => result.Refused is null && Workbook.IsPublic(result.Group)))
        {
            Line(text);
            Line(text, "**`" + result.Id + "`**");
            Line(text);
            foreach (IGrouping<string, PageResult> sheet in result.Pages.GroupBy(static page => page.Sheet ?? AllSheets, StringComparer.Ordinal))
            {
                Line(text, "- " + Cell(sheet.Key) + ": " + Runs([.. sheet]));
            }
        }

        return text.ToString();
    }

    /// <summary>The pages of one sheet in words: <c>1 alike 97; 2-13 different 31-44; 14 missing</c>.</summary>
    internal static string Runs(IReadOnlyList<PageResult> pages)
    {
        List<string> runs = [];
        for (int from = 0; from < pages.Count;)
        {
            int to = from;
            while (to + 1 < pages.Count && pages[to + 1].Verdict == pages[from].Verdict)
            {
                to++;
            }

            string verdict = pages[from].Verdict switch
            {
                Verdict.Extra => "too many",
                Verdict other => other.ToString().ToLowerInvariant(),
            };
            string run = (from == to ? "page " + pages[from].Page : "pages " + pages[from].Page + "-" + pages[to].Page) + " " + verdict;
            if (pages[from] is { Excel: not null, Ours: not null })
            {
                double least = pages.Skip(from).Take(to - from + 1).Min(static page => page.Likeness);
                double most = pages.Skip(from).Take(to - from + 1).Max(static page => page.Likeness);
                run += " (" + Number(least) + (least < most ? " to " + Number(most) : string.Empty) + ")";
            }

            runs.Add(run);
            from = to + 1;
        }

        return string.Join("; ", runs);
    }

    internal static string Name(Group group) => group switch
    {
        Group.Ours => "Our own, made in Excel",
        Group.Corpus => "Public test workbooks with something on them",
        Group.Hard => "The hard ones, by themselves",
        Group.Templates => "Templates that come with Excel",
        Group.Gallery => "Templates from Excel's own gallery",
        _ => "Private workbooks",
    };

    internal static string Number(double? value) =>
        value?.ToString("0.0", CultureInfo.InvariantCulture) ?? "-";

    private static void Totals(StringBuilder text, PublishedTable table, Func<Group, bool> isMeant)
    {
        List<(string Name, GroupResult Result)> rows =
        [
            .. table.Groups.Where(group => isMeant(group.Key) && group.Value.Workbooks > 0)
                .Select(static group => (Name(group.Key), group.Value)),
        ];
        if (isMeant(Group.Ours))
        {
            rows.Add(("**Together**", table.Together));
            if (table.Groups.GetValueOrDefault(Group.Hard) is { Workbooks: > 0 } hard)
            {
                rows.Add(("**" + Name(Group.Hard) + "**", hard));
            }
        }

        Line(text, "| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |");
        Line(text, "|---|--:|--:|--:|--:|--:|");
        foreach ((string name, GroupResult result) in rows)
        {
            Row(text, name, result);
        }

        Line(text);
        Line(text, "| Their pages | How many | Alike | Close | Different | Missing | Too many |");
        Line(text, "|---|--:|--:|--:|--:|--:|--:|");
        foreach ((string name, GroupResult result) in rows)
        {
            PageRow(text, name, result);
        }
    }

    private static void Row(StringBuilder text, string name, GroupResult result) =>
        Line(text, "| " + name + " | " + result.Workbooks + " | " + Number(result.Likeness) + " | " + result.Alike
            + " | " + result.SamePages + " | " + result.AllWords + " |");

    private static void PageRow(StringBuilder text, string name, GroupResult result) =>
        Line(text, "| " + name + " | " + result.Pages + " | " + result.PagesAlike + " | " + result.PagesClose
            + " | " + result.PagesDifferent + " | " + result.PagesMissing + " | " + result.PagesExtra + " |");

    private static string Cell(string value) => value
        .Replace("|", "\\|", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace('\n', ' ')
        .Replace("\r", string.Empty, StringComparison.Ordinal);

    private static void Line(StringBuilder text, string line = "") => text.Append(line).Append('\n');
}
