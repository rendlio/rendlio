using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>What a run wants of the formulas of its workbook (FS-11 §3.1).</summary>
/// <param name="Mode">
/// <see cref="RecalcMode.Off"/> prints the saved results and nothing else;
/// <see cref="RecalcMode.Auto"/> calculates a workbook that needs it; <see cref="RecalcMode.StrictV1"/>
/// calculates every workbook, and refuses the run when that cannot be done.
/// </param>
/// <param name="ReferenceDate">What <c>TODAY</c> and <c>NOW</c> give.</param>
/// <param name="EngineFactory">
/// The formula engine, or <see langword="null"/> for the native one beside the assembly.
/// </param>
/// <param name="Culture">
/// What the run writes numbers and dates in, for the texts a chart takes from calculated cells, or
/// <see langword="null"/> for <c>en-US</c>.
/// </param>
public sealed record WorkbookCalculationRequest(
    RecalcMode Mode,
    DateOnly ReferenceDate,
    Func<IRecalcEngine?>? EngineFactory = null,
    CultureSpec? Culture = null);

/// <summary>
/// The formulas of a loaded workbook: their saved results, or new ones for all of them (FS-11 §2 and §3).
/// </summary>
internal static class WorkbookCalculation
{
    private const string TooMuchText =
        "the workbook is too large to be read once more for the texts of its formulas";

    private const string RefusedDetail =
        "This keeps the formulas of the workbook from being calculated. A cell whose result was not saved "
        + "prints empty, and the others print the saved one (FS-11 §3.3).";

    /// <summary>Decides, calculates and reports.</summary>
    /// <param name="package">The container, still open.</param>
    /// <param name="graph">Its parts.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run's report.</param>
    /// <param name="workbook">The workbook as the file holds it.</param>
    /// <param name="request">What is wanted, or <see langword="null"/> for the saved results.</param>
    /// <returns>The workbook to print, the report's counts, and whether its results are new.</returns>
    /// <exception cref="FormulasRefusedException">
    /// The run wants every formula calculated and that cannot be done.
    /// </exception>
    internal static (WorkbookModel Workbook, FormulaReport Formulas, bool IsCalculated) Apply(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        WorkbookModel workbook,
        WorkbookCalculationRequest? request)
    {
        RecalcMode mode = request?.Mode ?? RecalcMode.Off;
        if (request is not null && (mode == RecalcMode.StrictV1 || mode == RecalcMode.Auto && NeedsResults(workbook)))
        {
            RecalculationResult result = Calculate(package, graph, governor, workbook, request);
            if (result.Workbook is { } calculated)
            {
                return (calculated, Calculated(workbook, result, graph, report), IsCalculated: result.Cells > 0);
            }

            bool isStrict = mode == RecalcMode.StrictV1;
            Refuse(result.Refusals, workbook, isStrict, graph, report);
            if (isStrict)
            {
                throw new FormulasRefusedException(
                    isWithoutEngine: result.Refusals.All(static one => one.Code == RecalcWarnings.EngineUnavailable))
                {
                    Formulas = Counted(workbook, RecalcMode.StrictV1, cells: null),
                };
            }
        }

        // §2.1–§2.2 then §2.3, in the order CachedValues and Staleness document.
        FormulaReport formulas = CachedValues.ReportOffMode(workbook, report);
        Staleness.Detect(package, graph, governor, report, workbook);
        return (workbook, formulas, IsCalculated: false);
    }

    /// <summary>
    /// Whether Excel would calculate the workbook on opening it for a reason the file states: a formula
    /// without a result, the request to, or results that no Excel calculated. With calculation set to manual
    /// it does not (FS-11 §3.1).
    /// </summary>
    private static bool NeedsResults(WorkbookModel workbook) =>
        !workbook.Detections.ManualCalculation
        && (workbook.Detections.FullCalcOnLoad || workbook.Detections.ResultsOfNoExcel
            ? FormulaCells(workbook).Any()
            : HasEmptyCells(workbook));

    private static bool HasEmptyCells(WorkbookModel workbook) =>
        FormulaCells(workbook).Any(static cell => !cell.Formula!.HasCachedValue);

    /// <summary>
    /// Whether every formula has 0 for its result, texts and dates as well: what XlsxWriter and the streaming
    /// writers of Apache POI and NPOI save, which calculate nothing.
    /// </summary>
    private static bool HasZerosOnly(WorkbookModel workbook) =>
        (workbook.Detections.FullCalcOnLoad || workbook.Detections.ResultsOfNoExcel)
        && FormulaCells(workbook).All(static cell => cell.Value is Model.CellValue.Number { Value: 0 });

    private static IEnumerable<Cell> FormulaCells(WorkbookModel workbook) =>
        workbook.Sheets
            .SelectMany(static sheet => sheet.Rows)
            .SelectMany(static row => row.Cells)
            .Where(static cell => cell.Formula is not null);

    private static RecalculationResult Calculate(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        WorkbookModel workbook,
        WorkbookCalculationRequest request)
    {
        if (FormulaTextReader.Read(package, graph, governor) is not { } texts)
        {
            RecalculationRefusal refusal = new(
                RecalcWarnings.NotCalculatedAsExcel, [TooMuchText, FormulaCells(workbook).Count()], Location: null);
            return new RecalculationResult(null, 0, 0, [refusal]);
        }

        return Recalculation.Run(
            workbook,
            texts,
            RecalcCfExpressionEvaluator.SourceOf(workbook, request.ReferenceDate, governor, request.EngineFactory),
            RecalcProfile.Published,
            new TextInFormat(workbook).Write,
            governor);
    }

    private static FormulaReport Calculated(
        WorkbookModel workbook,
        RecalculationResult result,
        OpcPartGraph graph,
        ReportBuilder report)
    {
        if (result.Cells > 0)
        {
            report.Warn(
                RecalcWarnings.FormulasCalculated,
                WarningSeverity.Info,
                [result.Cells, result.Functions],
                location: null);
            report.Add(Features.F_REC_StrictV1, FeatureStatus.Rendered, WorkbookLocation(graph));
        }

        return Counted(workbook, RecalcMode.StrictV1, result.Cells);
    }

    /// <summary>
    /// Every reason in the report. It is content that is not rendered where a cell prints empty for it, or all
    /// of them the 0 that stands for no result, and a remark where every cell has a saved result to print.
    /// </summary>
    private static void Refuse(
        IReadOnlyList<RecalculationRefusal> refusals,
        WorkbookModel workbook,
        bool isStrict,
        OpcPartGraph graph,
        ReportBuilder report)
    {
        bool hasZerosOnly = HasZerosOnly(workbook);
        bool isLoss = isStrict || hasZerosOnly || HasEmptyCells(workbook);
        foreach (RecalculationRefusal refusal in refusals)
        {
            report.Warn(
                refusal.Code,
                isLoss ? WarningSeverity.Warn : WarningSeverity.Info,
                [.. refusal.Arguments],
                refusal.Location);

            // A build without the engine is a fact about the build, and what it costs is in the cells
            // without a result (§2.2), where there are such.
            if (isLoss && (refusal.Code != RecalcWarnings.EngineUnavailable || hasZerosOnly))
            {
                report.Add(
                    Features.F_REC_ProfileViolation,
                    FeatureStatus.Unsupported,
                    refusal.Location ?? WorkbookLocation(graph),
                    RefusedDetail);
            }
        }
    }

    private static FormulaReport Counted(WorkbookModel workbook, RecalcMode mode, int? cells)
    {
        int all = 0;
        int missing = 0;
        foreach (Cell cell in FormulaCells(workbook))
        {
            all++;
            missing += cell.Formula!.HasCachedValue ? 0 : 1;
        }

        return new FormulaReport(all, missing, mode, cells);
    }

    private static ReportLocation WorkbookLocation(OpcPartGraph graph) =>
        ReportLocation.ForObject(null, graph.Workbook?.Part?.Name ?? "xl/workbook.xml");
}
