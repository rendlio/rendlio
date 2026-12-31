using System.Globalization;
using System.Net;
using System.Text;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>
/// The page to look at: Excel's page on the left, ours on the right, the worst workbook first. It shows
/// everything, so it stays in the store.
/// </summary>
internal static class LookPage
{
    internal static string Html(
        Store store,
        IReadOnlyList<WorkbookResult> results,
        IReadOnlyDictionary<string, Seen> seen,
        string day,
        bool whole)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(seen);

        List<WorkbookResult> compared =
        [
            // The hard ones behind the others: on top they would hide the workbooks that people have.
            .. results.Where(static result => result.Refused is null)
                .OrderBy(static result => result.Group == Group.Hard)
                .ThenBy(static result => result.Likeness)
                .ThenBy(static result => result.Id, StringComparer.Ordinal),
        ];
        var html = new StringBuilder();
        html.Append("<!doctype html>\n<html lang=\"en\">\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width\">\n<title>Real workbooks: Excel and Rendlio Sheets</title>\n")
            .Append("<style>").Append(Style).Append("</style>\n")
            .Append("<header><h1>Excel on the left, Rendlio Sheets on the right</h1>\n<p>")
            .Append(whole ? Total(results) : "Some of the workbooks only, so there is no total.")
            .Append(" Measured on ").Append(day)
            .Append(". <strong>Not for publication:</strong> it shows workbooks that belong to others.</p>\n");

        html.Append("<table><thead><tr><th>Workbook<th>Likeness<th>Pages: Excel, ours<th>Words: missing, extra<th>What is different first</thead>\n");
        WorkbookResult? hard = compared.Find(static result => result.Group == Group.Hard);
        foreach (WorkbookResult result in compared)
        {
            if (result == hard)
            {
                html.Append("<tr><th colspan=\"5\">").Append(Text(Table.Name(Group.Hard))).Append('\n');
            }

            html.Append("<tr><td><a href=\"#").Append(Text(result.Id)).Append("\">").Append(Text(result.Id)).Append("</a> ")
                .Append(Text(result.Title == result.Id ? string.Empty : result.Title))
                .Append("<td>").Append(Table.Number(result.Likeness))
                .Append("<td>").Append(result.ExcelPages).Append(", ").Append(result.OurPages)
                .Append("<td>").Append(result.WordsMissing).Append(", ").Append(result.WordsExtra)
                .Append("<td>").Append(Text(Reason(result, seen))).Append('\n');
        }

        html.Append("</table>");
        List<WorkbookResult> refused = [.. results.Where(static result => result.Refused is not null)];
        if (refused.Count > 0)
        {
            html.Append("<p>Excel does not print ")
                .AppendJoin(", ", refused.Select(static result => Text(result.Id) + " (" + Text(result.Refused!) + ")")).Append(".</p>");
        }

        html.Append("</header>\n");
        foreach (WorkbookResult result in compared)
        {
            Section(html, store, result, Reason(result, seen));
        }

        return html.Append("</html>\n").ToString();
    }

    private static string Total(IReadOnlyList<WorkbookResult> results)
    {
        var all = GroupResult.Of(results.Where(static result => Workbook.MakesTheNumber(result.Group)));
        var hard = GroupResult.Of(results.Where(static result => result.Group == Group.Hard));
        List<string> beside =
        [
            .. Enum.GetValues<Group>().Where(static group => !Workbook.IsPublic(group))
                .Select(group => (Name: Table.Name(group), Result: GroupResult.Of(results.Where(result => result.Group == group))))
                .Where(static group => group.Result.Workbooks > 0)
                .Select(static group => group.Name + ", " + group.Result.Workbooks + " workbooks: <b>" + Table.Number(group.Result.Likeness) + "</b>"),
        ];
        return "<b>" + Table.Number(all.Likeness) + " of 100</b> over the " + all.Workbooks + " workbooks that everybody may have, and their "
            + all.Pages + " pages. "
            + (hard.Workbooks == 0 ? string.Empty : "<b>" + Table.Number(hard.Likeness) + " of 100</b> over the " + hard.Workbooks
                + " hard ones by themselves, and their " + hard.Pages + " pages. Of the first " + all.Workbooks + ": ")
            + "Every page alike: " + all.Alike + ". As many pages as Excel on every sheet: " + all.SamePages
            + ". Every number and word there: " + all.AllWords + "."
            + (beside.Count > 0 ? " Beside them, each group by itself: " + string.Join("; ", beside) + "." : string.Empty);
    }

    private static string Reason(WorkbookResult result, IReadOnlyDictionary<string, Seen> seen)
    {
        Seen? noted = seen.GetValueOrDefault(result.Id);
        string reason = Table.First(result, noted) ?? "nothing";
        return noted is null || result.First is null ? reason : reason + " [" + noted.Area + "]";
    }

    private static void Section(StringBuilder html, Store store, WorkbookResult result, string reason)
    {
        string folder = store.OurFolder(result.Id);
        IReadOnlyList<int> shown = Comparison.Shown(result.Pages);
        html.Append("<section id=\"").Append(Text(result.Id)).Append("\"><h2>").Append(Text(result.Id))
            .Append(Text(result.Title == result.Id ? string.Empty : " " + result.Title)).Append(": ").Append(Table.Number(result.Likeness))
            .Append("</h2>\n<p>").Append(Text(Table.Name(result.Group))).Append(". ").Append(Text(reason)).Append(". Found by the program: ")
            .Append(Text(result.First?.Text ?? "nothing"));
        if (shown.Count < result.Pages.Count)
        {
            html.Append(". Shown are ").Append(shown.Count).Append(" of ").Append(result.Pages.Count)
                .Append(" pages: the first ones and the worst ones");
        }

        html.Append(".</p>\n");
        foreach (int at in shown)
        {
            PageResult page = result.Pages[at];
            html.Append("<figure class=\"").Append(page.Verdict.ToString().ToLowerInvariant()).Append("\"><figcaption>")
                .Append(Text(page.Sheet ?? "Document")).Append(", page ").Append(page.Page).Append(": <b>")
                .Append(Table.Number(page.Likeness)).Append("</b> ").Append(page.Verdict.ToString().ToLowerInvariant());
            if (page.WordsMissing + page.WordsExtra > 0)
            {
                html.Append(", ").Append(page.WordsMissing).Append(" of the words missing and ").Append(page.WordsExtra).Append(" too many");
            }

            html.Append("</figcaption>");
            Picture(html, store, Comparison.Picture(folder, at, "excel"), page.Excel, "Excel");
            Picture(html, store, Comparison.Picture(folder, at, "ours"), page.Ours, "Rendlio Sheets");
            html.Append("</figure>\n");
        }

        html.Append("</section>\n");
    }

    private static void Picture(StringBuilder html, Store store, string path, int? page, string side)
    {
        if (page is null)
        {
            html.Append("<div>").Append(side).Append(" prints no such page.</div>");
            return;
        }

        string link = Path.GetRelativePath(store.Output, path).Replace('\\', '/');
        html.Append("<a href=\"").Append(link).Append("\"><img loading=\"lazy\" src=\"").Append(link).Append("\" alt=\"")
            .Append(side).Append(", page ").Append(page.Value.ToString(CultureInfo.InvariantCulture)).Append("\"></a>");
    }

    private static string Text(string value) => WebUtility.HtmlEncode(value);

    private const string Style = """

        :root { color-scheme: light; font: 15px/1.5 system-ui, sans-serif; color: #1d2430; background: #eef0f3; }
        body { margin: 0; }
        header, section { max-width: 1500px; margin: 0 auto; padding: 1.5rem; }
        h1 { font-size: 1.6rem; margin: 0 0 .5rem; }
        h2 { font-size: 1.2rem; margin: 0; position: sticky; top: 0; background: #eef0f3; padding: .6rem 0; z-index: 1; }
        table { border-collapse: collapse; background: #fff; width: 100%; font-size: .9rem; }
        th, td { text-align: left; vertical-align: top; padding: .3rem .6rem; border-bottom: 1px solid #dfe3e8; }
        td:nth-child(2), td:nth-child(3), td:nth-child(4) { white-space: nowrap; font-variant-numeric: tabular-nums; }
        section { border-top: 2px solid #c4cad3; }
        figure { display: grid; grid-template-columns: 1fr 1fr; gap: .8rem; margin: 0 0 1.5rem; align-items: start; }
        figcaption { grid-column: 1 / -1; border-left: 5px solid #b3402e; padding-left: .6rem; }
        .alike figcaption { border-color: #2e7d4f; }
        .close figcaption { border-color: #c98a1b; }
        img { width: 100%; background: #fff; box-shadow: 0 1px 4px rgb(0 0 0 / .3); }
        figure div { background: #fff; padding: 3rem; text-align: center; color: #5c6675; }

        """;
}
