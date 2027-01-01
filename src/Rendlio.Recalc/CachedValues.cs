using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Recalc;

/// <summary>
/// Mode <c>--recalculate=off</c> (FS-11 §2), the default and only mode at M1: the values the
/// workbook was last saved with, reported honestly.
/// </summary>
/// <remarks>
/// <para>Nothing here evaluates anything — FS-11 §1 makes that a permanent exclusion. Decoding
/// the cached values is the parser's (FS-01 §4.3, §4.5), so by the time this runs every value is
/// already typed and every formula cell already knows whether it carried one. What is left is
/// the part FS-11 owns: counting the formula cells (§2.1), reporting the ones with no cached
/// result (§2.2), and filling the report's <c>formulas</c> object (§2.6).</para>
/// <para>A pure function over the finished model, deliberately. Running it over the model rather
/// than inside the streamed parse means the per-sheet count W6001 quotes is the count of cells
/// that actually reached the model — a cell that was superseded by a later declaration for the
/// same address (FS-01 §3) is not in it — and the retained locations follow row/column order
/// rather than the order the file happened to write them in.</para>
/// </remarks>
public static class CachedValues
{
    /// <summary>
    /// The wording for every <c>F-REC-missing-cache</c> occurrence. One string because FS-09 §6
    /// aggregates by (feature, status) and keeps the first non-null detail, so a per-cell wording
    /// would be a lottery over which one the report shows; the per-cell facts are the locations.
    /// </summary>
    public const string MissingCacheDetail =
        "A formula cell carries no cached result and no inline string, so there is no value to render and the "
        + "cell prints empty. Fills and borders still render. Status skipped rather than unsupported: the result "
        + "is missing from the input, which is a data deficiency and not an engine capability gap, so it never "
        + "raises the exit code above 1.";

    /// <summary>The detail of a cell that shows a saved value which the moment decides, or something no reference names.</summary>
    public const string VolatileDetail =
        "The cell's formula calls a function whose value depends on the moment or on something that no reference "
        + "names, such as TODAY, RAND or INDIRECT. The page shows the value saved in the file. Excel may calculate it "
        + "again when it opens the workbook.";

    /// <summary>The detail of a cell that shows a saved value which comes from another workbook.</summary>
    public const string AnotherWorkbookDetail =
        "The cell's formula refers to another workbook, which is never opened. The page shows the value saved in the "
        + "file.";

    /// <summary>
    /// Applies FS-11 §2.1, §2.2 and §2.4 to a parsed workbook and returns §2.6's report block.
    /// </summary>
    /// <param name="workbook">The model, as FS-01's parse left it.</param>
    /// <param name="report">The run accumulator; W6001 and the occurrences land here.</param>
    /// <returns>
    /// The <c>formulas</c> object for <see cref="ReportEnvelope"/>: <c>cellsTotal</c>,
    /// <c>cachedMissing</c>, <c>recalcMode: "off"</c>, and no <c>closureSize</c> — §2.6 omits it
    /// in off mode.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static FormulaReport ReportOffMode(WorkbookModel workbook, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(report);

        int cellsTotal = 0;
        int cachedMissing = 0;

        // Workbook order, which is the order the model already holds the sheets in (FS-01 §3:
        // "model assembly and warning emission follow sheet order"). One W6001 per affected sheet
        // in that order is what makes the warning list reproducible.
        foreach (Sheet sheet in workbook.Sheets)
        {
            int missing = 0;
            foreach (Row row in sheet.Rows)
            {
                foreach (Cell cell in row.Cells)
                {
                    if (cell.Formula is null)
                    {
                        continue;
                    }

                    // §2.1 step 1: every formula cell counts, cached or not.
                    cellsTotal++;
                    if (cell.Formula.HasCachedValue)
                    {
                        ReportSavedValue(cell, cell.Formula, sheet.Name, report);
                        continue;
                    }

                    // §2.2 steps 2–3. The cell already renders empty — FS-01 §4.5 rule 3 gave it
                    // CellValue.Blank — so this records the decision rather than making it.
                    missing++;
                    report.Add(
                        Features.F_REC_MissingCache,
                        FeatureStatus.Skipped,
                        ReportLocation.ForCell(sheet.Name, cell.Ref.ToA1()),
                        MissingCacheDetail);
                }
            }

            if (missing == 0)
            {
                continue;
            }

            cachedMissing += missing;

            // §2.2 step 4: "one warning W6001 per sheet that has at least one such cell (the
            // per-sheet count goes into the message template; per-cell locations live in the
            // feature occurrence list, not in the warnings array)".
            report.Warn(
                RecalcWarnings.MissingCachedResult,
                WarningSeverity.Warn,
                [sheet.Name, missing],
                ReportLocation.ForSheet(sheet.Name));
        }

        return new FormulaReport(cellsTotal, cachedMissing, RecalcMode.Off, ClosureSize: null);
    }

    /// <summary>§2.4: names a cell whose saved value depends on more than the cells of the workbook.</summary>
    private static void ReportSavedValue(Cell cell, CellFormula formula, string sheet, ReportBuilder report)
    {
        if (formula.IsVolatile)
        {
            report.Add(
                Features.F_REC_Volatile,
                FeatureStatus.Skipped,
                ReportLocation.ForCell(sheet, cell.Ref.ToA1()),
                VolatileDetail);
        }

        if (formula.ReadsAnotherWorkbook)
        {
            report.Add(
                Features.F_REC_ExternalRef,
                FeatureStatus.Skipped,
                ReportLocation.ForCell(sheet, cell.Ref.ToA1()),
                AnotherWorkbookDetail);
        }
    }
}
