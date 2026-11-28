using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// One worksheet's page count, as Excel reported it at export (FS-13 §2.2 rule 3, sidecar v2).
/// </summary>
/// <param name="Name">The sheet's name, verbatim from <c>Worksheets(i).Name</c>.</param>
/// <param name="Visible">
/// Whether <c>Worksheets(i).Visible</c> was <c>xlSheetVisible</c>. Recorded because a hidden sheet
/// is not exported and therefore contributes no page to the document, so a reader summing this list
/// without it would get a total no PDF has.
/// </param>
/// <param name="Pages">
/// <c>Worksheets(i).PageSetup.Pages.Count</c> — how many pages Excel would print for that sheet
/// under the pinned export settings.
/// </param>
/// <remarks>
/// <para><strong>Here rather than beside the sidecar reader, because it has two readers.</strong>
/// <c>OracleRecord</c> in <c>tests/Rendlio.Harness.Cli</c> writes and parses it, and
/// <see cref="SheetPageCounts"/> below compares it; that project references this one and not the
/// other way round, so the shape lives at the lower end of the edge and neither side declares it
/// twice.</para>
/// </remarks>
internal sealed record OracleSheetPages(string Name, bool Visible, int Pages);

/// <summary>
/// One sheet as the candidate's FS-09 §2 compat report declares it — the other side of FS-13 §3
/// step 3's per-sheet comparison.
/// </summary>
/// <param name="Name">FS-09 §2's <c>name</c>.</param>
/// <param name="Index">FS-09 §2's <c>index</c>, the workbook's own order.</param>
/// <param name="Printed">FS-09 §2's <c>printed</c>.</param>
/// <param name="Pages">
/// FS-09 §2's optional <c>pages</c> — how many pages the sheet contributed — or null where the
/// report carries none, which is what a run that never paginated writes.
/// </param>
internal sealed record ReportedSheet(string Name, int Index, bool Printed, int? Pages);

/// <summary>
/// One sheet's two page counts, as FS-13 §3 step 3's per-sheet comparison reads them.
/// </summary>
/// <param name="Name">The sheet, by the name both sides call it.</param>
/// <param name="Oracle">What Excel reported.</param>
/// <param name="Candidate">What the candidate's compat report declared.</param>
internal sealed record SheetPagePair(string Name, int Oracle, int Candidate)
{
    /// <summary>Whether the two agree.</summary>
    internal bool Match => Oracle == Candidate;
}

/// <summary>
/// FS-13 §3 step 3's per-sheet half: the oracle sidecar's <c>sheetPages</c> against the candidate
/// compat report's <c>sheets[]</c>, paired by sheet name.
/// </summary>
/// <remarks>
/// <para><strong>Paired by NAME, and that is not a convenience.</strong> The oracle's ordinal is
/// Excel's <c>Worksheets</c> position, which skips chart sheets; the candidate's <c>index</c> is
/// FS-09 §2's workbook order, which does not. A workbook with a chart sheet in the middle of it
/// would pair every later sheet against the wrong one, and the resulting findings would name sheets
/// that are fine and miss the sheet that is not. The name is the one key both sides read out of the
/// same file.</para>
/// <para><strong>Only sheets both sides have are compared, and the rest are not findings.</strong>
/// An oracle row with no candidate row — or the reverse — is a disagreement about which sheets
/// exist, which is a fact about parsing rather than about pagination, and FS-13 §3.1's closed set
/// has no code for it. Recording it under a page-count code would put a CRITICAL naming a page count
/// on a sheet whose page count nobody measured. It is reported as an unpaired name on the
/// <c>pagecount</c> table instead, where a reader can see it.</para>
/// <para><strong>Hidden oracle sheets are excluded, not compared as zero.</strong> A sheet Excel did
/// not export has no <c>PageSetup.Pages</c> reading behind the number it reports — the workbook's
/// last-saved pagination is what <c>Pages.Count</c> answers with — so comparing it would be
/// comparing a measurement on one side against a leftover on the other.</para>
/// </remarks>
internal static class SheetPageCounts
{
    /// <summary>
    /// Pairs the two sides by sheet name.
    /// </summary>
    /// <param name="oracle">The sidecar's <c>sheetPages</c>.</param>
    /// <param name="candidate">The compat report's <c>sheets[]</c>.</param>
    /// <returns>
    /// One pair per sheet both sides declare with a page count, in the oracle's own order; empty
    /// when either side has nothing to compare.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static IReadOnlyList<SheetPagePair> Pair(
        IReadOnlyList<OracleSheetPages> oracle,
        IReadOnlyList<ReportedSheet> candidate)
    {
        ArgumentNullException.ThrowIfNull(oracle);
        ArgumentNullException.ThrowIfNull(candidate);

        // A name the candidate declares twice is dropped from the lookup rather than resolved to
        // one of the two: FS-01 forbids duplicate sheet names, so a report carrying them is a
        // document this comparison cannot read, and picking the first would attribute one sheet's
        // pages to another.
        Dictionary<string, ReportedSheet?> reported = new(StringComparer.Ordinal);
        foreach (ReportedSheet sheet in candidate)
        {
            reported[sheet.Name] = reported.ContainsKey(sheet.Name) ? null : sheet;
        }

        List<SheetPagePair> pairs = [];
        foreach (OracleSheetPages sheet in oracle)
        {
            if (!sheet.Visible)
            {
                continue;
            }

            if (reported.TryGetValue(sheet.Name, out ReportedSheet? match)
                && match is { Pages: { } pages })
            {
                pairs.Add(new SheetPagePair(sheet.Name, sheet.Pages, pages));
            }
        }

        return pairs;
    }

    /// <summary>
    /// FS-13 §3 step 3's per-sheet findings: one <c>C-SHEET-PAGE-COUNT</c> per diverging sheet.
    /// </summary>
    /// <param name="pairs">What <see cref="Pair"/> produced.</param>
    /// <returns>The findings, in the order the pairs arrived.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pairs"/> is null.</exception>
    /// <remarks>
    /// No page number: a sheet is not a page, and the step-3 comparison happens before any page has
    /// been paired. <c>Detail</c> carries the sheet and both counts, which is what RUBRIC §1.3 asks
    /// a cited finding to be reproducible from.
    /// </remarks>
    internal static IReadOnlyList<PipelineFinding> Findings(IReadOnlyList<SheetPagePair> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);

        return
        [
            .. pairs
                .Where(static pair => !pair.Match)
                .Select(static pair => new PipelineFinding(
                    FindingCodes.SheetPageCount,
                    null,
                    "sheet '" + pair.Name + "': oracle prints "
                        + pair.Oracle.ToString(CultureInfo.InvariantCulture)
                        + " page(s), candidate prints "
                        + pair.Candidate.ToString(CultureInfo.InvariantCulture))),
        ];
    }
}
