using Rendlio.Model;

namespace Rendlio.Engine;

/// <summary>
/// What is known of the copies of cells that the charts and the linked shapes of a workbook hold (FS-11 §3.6).
/// </summary>
/// <param name="MayBeOld">Whether they can say something else than the cells: new results, or a file that no Excel saved.</param>
/// <param name="AwaitResults">Whether Excel would calculate the cells that have no result, which was not done here.</param>
/// <param name="HaveZerosOnly">Whether 0 stands for every result that is not there.</param>
/// <param name="AreByHand">Whether calculation is set to manual, so that Excel calculates nothing either.</param>
internal sealed record CellCopies(bool MayBeOld, bool AwaitResults, bool HaveZerosOnly, bool AreByHand)
{
    /// <summary>The copies of a workbook.</summary>
    /// <param name="workbook">The workbook, with the results that are printed.</param>
    /// <param name="isCalculated">Whether its formulas were calculated.</param>
    internal static CellCopies Of(WorkbookModel workbook, bool isCalculated)
    {
        WorkbookDetections file = workbook.Detections;

        bool awaitResults = !isCalculated && !file.ManualCalculation;
        return new CellCopies(
            isCalculated || file.FullCalcOnLoad || file.ResultsOfNoExcel,
            awaitResults,
            awaitResults && WorkbookCalculation.HasZerosOnly(workbook),
            !isCalculated && file.ManualCalculation);
    }

    /// <summary>Whether a cell cannot take the place of its copy: a formula whose result is not known.</summary>
    /// <param name="cell">The cell, or <see langword="null"/> for an empty one.</param>
    internal bool IsWithoutResult(Cell? cell) =>
        AwaitResults && cell?.Formula is { } formula && (HaveZerosOnly || !formula.HasCachedValue);

    /// <summary>
    /// A cell as a chart reads it. A formula without a result that Excel does not calculate is a text without a letter there:
    /// 0 among the values, and no day among the categories.
    /// </summary>
    /// <param name="cell">The cell, or <see langword="null"/> for an empty one.</param>
    internal Cell? InAChart(Cell? cell) =>
        AreByHand && cell is { Formula.HasCachedValue: false } ? cell with { Value = new CellValue.Text(RichText.Empty) } : cell;
}
