namespace Rendlio.Harness.RealWorkbooks;

/// <summary>Two pages that belong side by side; one of them may not exist.</summary>
/// <param name="Sheet">The sheet, or null when the pages could not be told apart by sheet.</param>
/// <param name="InSheet">Which page of the sheet, or of the document, from 1.</param>
/// <param name="Excel">The page of Excel's PDF, from 0, or null.</param>
/// <param name="Ours">The page of ours, from 0, or null.</param>
internal sealed record PagePair(string? Sheet, int InSheet, int? Excel, int? Ours);

/// <summary>
/// Which page of ours belongs beside which page of Excel's.
/// </summary>
/// <remarks>
/// Sheet by sheet, because one page too few on the first sheet would otherwise put every later sheet beside
/// a stranger and say that all of them are wrong. Where the pages of the sheets do not add up to the pages
/// of the document, on either side, nobody knows which page belongs to which sheet: then page by page.
/// </remarks>
internal static class PagePairs
{
    internal static IReadOnlyList<PagePair> Of(
        IReadOnlyList<SheetPages> excel,
        int excelPages,
        IReadOnlyList<SheetPages> ours,
        int ourPages)
    {
        ArgumentNullException.ThrowIfNull(excel);
        ArgumentNullException.ThrowIfNull(ours);

        List<SheetPages> left = [.. excel.Where(static sheet => sheet is { Visible: true, Pages: > 0 })];
        List<SheetPages> right = [.. ours.Where(static sheet => sheet is { Visible: true, Pages: > 0 })];
        if (left.Sum(static sheet => sheet.Pages) != excelPages
            || right.Sum(static sheet => sheet.Pages) != ourPages
            || right.DistinctBy(static sheet => sheet.Name, StringComparer.OrdinalIgnoreCase).Count() != right.Count)
        {
            return [.. Sheet(null, 0, excelPages, 0, ourPages)];
        }

        var starts = new Dictionary<string, (int From, int Pages)>(StringComparer.OrdinalIgnoreCase);
        int at = 0;
        foreach (SheetPages sheet in right)
        {
            starts[sheet.Name] = (at, sheet.Pages);
            at += sheet.Pages;
        }

        var pairs = new List<PagePair>();
        at = 0;
        foreach (SheetPages sheet in left)
        {
            (int from, int pages) = starts.Remove(sheet.Name, out (int From, int Pages) found) ? found : (0, 0);
            pairs.AddRange(Sheet(sheet.Name, at, sheet.Pages, from, pages));
            at += sheet.Pages;
        }

        // What only we print comes last, in the order we print it.
        foreach (SheetPages sheet in right.Where(sheet => starts.ContainsKey(sheet.Name)))
        {
            pairs.AddRange(Sheet(sheet.Name, 0, 0, starts[sheet.Name].From, sheet.Pages));
        }

        return pairs;
    }

    private static IEnumerable<PagePair> Sheet(string? name, int excelFrom, int excel, int oursFrom, int ours) =>
        Enumerable.Range(0, Math.Max(excel, ours)).Select(page => new PagePair(
            name,
            page + 1,
            page < excel ? excelFrom + page : null,
            page < ours ? oursFrom + page : null));
}
