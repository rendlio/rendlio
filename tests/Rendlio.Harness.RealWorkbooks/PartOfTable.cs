using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>
/// The published table over the workbooks that a run can have: without those that the file from GitHub goes without
/// (<see cref="LeftOut"/>). Before and after are then over the same workbooks, and a missing one is one that nobody left out.
/// </summary>
internal static class PartOfTable
{
    /// <summary>What a run is held against, and what it leaves to another computer.</summary>
    /// <param name="folder">The store.</param>
    /// <param name="before">The table, or null when there is none.</param>
    /// <param name="now">What was measured.</param>
    /// <returns>The table itself and no id, where nothing is left out.</returns>
    internal static (PublishedTable? Before, IReadOnlyList<string> Elsewhere) Of(string folder, PublishedTable? before, PublishedTable now)
    {
        ArgumentNullException.ThrowIfNull(now);
        IReadOnlyList<string> elsewhere = LeftOut.Of(folder, Ids(before), Ids(now));
        return before is null || elsewhere.Count == 0 ? (before, []) : (Without(before, elsewhere), elsewhere);
    }

    /// <summary>The table without some of the public test workbooks, with its numbers over the others.</summary>
    /// <param name="table">The table.</param>
    /// <param name="ids">Their ids.</param>
    /// <returns>The smaller table.</returns>
    internal static PublishedTable Without(PublishedTable table, IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(table);
        PublishedWorkbook[] left = [.. table.Workbooks.Where(workbook => !ids.Contains(workbook.Id, StringComparer.Ordinal))];

        return table with
        {
            Together = Counted(left),
            Groups = table.Groups.ToDictionary(
                static group => group.Key,
                group => group.Key == Group.Corpus
                    ? Counted(left.Where(static workbook => workbook.Id.StartsWith("PUB-", StringComparison.Ordinal)))
                    : group.Value),
            Workbooks = left,
        };
    }

    // Everything that Movement puts beside the numbers of a run. How many pages are alike, close or different does not
    // stand in the rows, and is asked of no table that is only compared with: those three are 0.
    private static GroupResult Counted(IEnumerable<PublishedWorkbook> workbooks)
    {
        PublishedWorkbook[] compared = [.. workbooks.Where(static workbook => workbook.Likeness is not null)];
        int paired = compared.Sum(static workbook => Pages(workbook).Count(static page => page != "-"));

        return new GroupResult(
            compared.Length,
            compared.Length == 0
                ? null
                : Math.Round(compared.Average(static workbook => workbook.Likeness!.Value), 1, MidpointRounding.AwayFromZero),
            compared.Count(static workbook => workbook.First is null),
            compared.Count(static workbook => !Pages(workbook).Contains("-")),
            compared.Count(static workbook => workbook is { WordsMissing: 0, WordsExtra: 0 }),
            compared.Sum(static workbook => Pages(workbook).Count()),
            PagesAlike: 0,
            PagesClose: 0,
            PagesDifferent: 0,
            compared.Sum(static workbook => workbook.ExcelPages) - paired,
            compared.Sum(static workbook => workbook.OurPages) - paired);
    }

    private static IEnumerable<string> Pages(PublishedWorkbook workbook) =>
        workbook.Pages.Values.SelectMany(static pages => pages.Split(' '));

    private static IEnumerable<string> Ids(PublishedTable? table) => table?.Workbooks.Select(static workbook => workbook.Id) ?? [];
}
