using System.Globalization;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>What a run says beside the published table: the number before and after, and what moved it.</summary>
internal static class Movement
{
    /// <summary>The lines a run ends with.</summary>
    /// <param name="before">The published table, or null when there is none yet.</param>
    /// <param name="now">What was measured.</param>
    /// <param name="whole">Whether that is everything. A part has no total.</param>
    /// <returns>The lines.</returns>
    internal static IReadOnlyList<string> Of(PublishedTable? before, PublishedTable now, bool whole)
    {
        ArgumentNullException.ThrowIfNull(now);

        List<string> lines = [];
        if (whole)
        {
            Totals(lines, before, now);
        }

        if (before is null)
        {
            return lines;
        }

        var old = before.Workbooks.ToDictionary(static workbook => workbook.Id, StringComparer.Ordinal);
        List<(PublishedWorkbook Was, PublishedWorkbook Is)> moved =
        [
            .. now.Workbooks
                .Where(workbook => old.TryGetValue(workbook.Id, out PublishedWorkbook? was) && !IsSame(was, workbook))
                .Select(workbook => (old[workbook.Id], workbook))
                .OrderBy(static one => one.workbook.Likeness - one.Item1.Likeness)
                .ThenBy(static one => one.workbook.Id, StringComparer.Ordinal),
        ];
        lines.AddRange(moved.Select(static one => Line(one.Was, one.Is)));
        if (moved.Count == 0)
        {
            lines.Add(whole && Compared(before).All(Compared(now).Contains)
                ? "No workbook differs from the published table."
                : "None of those that were measured differs from the published table.");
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
            .. Compared(before).Except(Compared(now), StringComparer.Ordinal),
            .. before.Groups
                .Where(group => !Workbook.IsPublic(group.Key) && group.Value.Workbooks > Count(now, group.Key))
                .Select(group => Table.Name(group.Key) + ": " + group.Value.Workbooks + " there, " + Count(now, group.Key) + " now"),
        ];
    }

    private static void Totals(List<string> lines, PublishedTable? before, PublishedTable now)
    {
        // A mean before and a mean after say something only over the same workbooks.
        string[] missing = before is null ? [] : [.. Compared(before).Except(Compared(now), StringComparer.Ordinal)];
        string[] added = before is null ? [] : [.. Compared(now).Except(Compared(before), StringComparer.Ordinal)];
        if (missing.Length > 0)
        {
            lines.Add("No total, because these are in the published table and were not measured now: "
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

        foreach ((Group group, GroupResult result) in now.Groups)
        {
            GroupResult? then = before?.Groups.GetValueOrDefault(group);
            if (result.Workbooks == 0 && then is null or { Workbooks: 0 })
            {
                continue;
            }

            lines.Add("  " + Table.Name(group) + ": " + (then is not null && then.Workbooks != result.Workbooks
                ? Table.Number(result.Likeness) + " over " + result.Workbooks + " (the published table has " + then.Workbooks + ")"
                : Before(then?.Likeness) + Table.Number(result.Likeness) + " over " + result.Workbooks));
        }
    }

    // One that Excel does not print is in the table and in no number.
    private static IEnumerable<string> Compared(PublishedTable table) =>
        table.Workbooks.Where(static workbook => workbook.Likeness is not null).Select(static workbook => workbook.Id);

    private static bool IsSame(PublishedWorkbook was, PublishedWorkbook now) =>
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

    private static int Wrong(PublishedWorkbook workbook) =>
        Math.Abs(workbook.OurPages - workbook.ExcelPages) + workbook.WordsMissing + workbook.WordsExtra;

    private static int Count(PublishedTable table, Group group) => table.Groups.GetValueOrDefault(group)?.Workbooks ?? 0;

    private static string Before(double? value) => value is null ? string.Empty : Table.Number(value) + " -> ";

    private static string Before(int? value) =>
        value is null ? string.Empty : value.Value.ToString(CultureInfo.InvariantCulture) + " -> ";
}
