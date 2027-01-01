using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc;

/// <summary>What calculating a workbook came to (FS-11 §3).</summary>
/// <param name="Workbook">
/// The workbook with every formula's result new, or <see langword="null"/> when it was refused: there is no
/// workbook with some of them new.
/// </param>
/// <param name="Cells">How many cells got a result.</param>
/// <param name="Functions">How many functions the formulas use.</param>
/// <param name="Refusals">Why it was refused, all reasons together. Empty when it was not.</param>
public sealed record RecalculationResult(
    WorkbookModel? Workbook,
    int Cells,
    int Functions,
    IReadOnlyList<RecalculationRefusal> Refusals);

/// <summary>One reason not to calculate a workbook, ready for the report.</summary>
/// <param name="Code">Its code, one of <see cref="RecalcWarnings"/>'.</param>
/// <param name="Arguments">What the code's message is filled with.</param>
/// <param name="Location">The first cell it was met in, or <see langword="null"/>.</param>
/// <param name="Count">How many formulas have it.</param>
public sealed record RecalculationRefusal(
    string Code,
    IReadOnlyList<object> Arguments,
    ReportLocation? Location,
    int Count = 1);

/// <summary>
/// Calculates the formulas of a workbook, all of them or none (FS-11 §3).
/// </summary>
/// <remarks>
/// Nothing here knows what a formula means. The engine reads it (FS-11 §1 constraint 1), the published
/// profile says whether its functions may be asked, and what is left is to hold the results until the last
/// one is there and to put them where they belong.
/// </remarks>
public static class Recalculation
{
    /// <summary>How many formulas are calculated between two looks at the clock and the token.</summary>
    internal const int BatchSize = 1024;

    /// <summary>
    /// The most cells the array formulas of a workbook may fill together. A few bytes of the file state the
    /// number for each, and nothing else bounds it.
    /// </summary>
    internal const int MostFilled = 1_000_000;

    /// <summary>Calculates a workbook.</summary>
    /// <param name="workbook">The workbook as the file holds it.</param>
    /// <param name="texts">
    /// Its worksheets with the texts of their formulas, from <see cref="FormulaTextReader.Read"/>.
    /// </param>
    /// <param name="engineSource">Where the engine comes from. Asked once, and only if there is a formula.</param>
    /// <param name="profile">The published profile.</param>
    /// <param name="text">What <c>TEXT</c> gives.</param>
    /// <param name="governor">The run's governor, asked between batches.</param>
    /// <returns>The calculated workbook, or every reason why there is none.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ResourceLimitException">The run passed its deadline or its memory cap.</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run.</exception>
    public static RecalculationResult Run(
        WorkbookModel workbook,
        IReadOnlyList<Sheet> texts,
        EngineSource engineSource,
        RecalcProfile profile,
        TextFunction text,
        ResourceGovernor governor)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(engineSource);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(governor);

        List<RecalculationRefusal> refusals = [];
        List<FormulaCell> formulas = Formulas(workbook, texts, refusals);
        if (formulas.Count == 0 && refusals.Count == 0)
        {
            return new RecalculationResult(workbook, 0, 0, []);
        }

        if (workbook.Detections.PrecisionAsDisplayed)
        {
            refusals.Add(new RecalculationRefusal(
                RecalcWarnings.NotCalculatedAsExcel,
                ["the workbook calculates with its numbers as they are shown", formulas.Count],
                Location: null,
                formulas.Count));
        }

        if (workbook.Sheets.FirstOrDefault(static sheet => sheet.TransitionEvaluation) is { } lotus)
        {
            refusals.Add(new RecalculationRefusal(
                RecalcWarnings.NotCalculatedAsExcel,
                ["a sheet that is calculated the way Lotus 1-2-3 did", formulas.Count],
                ReportLocation.ForSheet(lotus.Name),
                formulas.Count));
        }

        IRecalcEngine? engine = engineSource(out string? unavailable);
        if (engine is null)
        {
            refusals.Add(Unavailable(unavailable ?? "no reason was given"));
            return new RecalculationResult(null, 0, 0, refusals);
        }

        using (engine)
        {
            try
            {
                governor.Checkpoint(PipelineStage.Recalc);
                using IFormulaCalculation calculation = engine.LoadFormulas(
                    workbook, formulas, () => governor.Checkpoint(PipelineStage.Recalc));
                FormulaFacts facts = calculation.Facts;
                refusals.AddRange(facts.Refusals.Select(refusal => Of(refusal, workbook)));
                refusals.AddRange(OutsideProfile(facts.Calls, profile, workbook));
                if (refusals.Count > 0)
                {
                    return new RecalculationResult(null, 0, 0, refusals);
                }

                var results = new Dictionary<CellRef, CellValue>[workbook.Sheets.Count];
                while (true)
                {
                    governor.Checkpoint(PipelineStage.Recalc);
                    IReadOnlyList<CalculatedCell> batch = calculation.Calculate(BatchSize, text);
                    if (batch.Count == 0)
                    {
                        break;
                    }

                    foreach ((SheetCell at, EngineValue value) in batch)
                    {
                        (results[at.SheetIndex] ??= [])[at.Cell] = value.ToCellValue();
                    }
                }

                int functions = facts.Calls.Select(static call => call.Call.Function)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
                return new RecalculationResult(WithResults(workbook, results), facts.Cells, functions, []);
            }
            catch (RecalcEngineException failure)
            {
                // A value came up that only Excel can read, or the engine failed. Either way the results that
                // are there already are of no use without the others.
                RecalculationRefusal refusal = failure.Status == RecalcEngineException.Refused
                    ? new RecalculationRefusal(RecalcWarnings.NotCalculatedAsExcel, [failure.Message, 1], Location: null)
                    : Unavailable(failure.Message);
                return new RecalculationResult(null, 0, 0, [refusal]);
            }
        }
    }

    /// <summary>The formulas of the workbook in one list, a shared one after the cell that holds its text.</summary>
    private static List<FormulaCell> Formulas(
        WorkbookModel workbook,
        IReadOnlyList<Sheet> texts,
        List<RecalculationRefusal> refusals)
    {
        List<FormulaCell> formulas = [];
        long all = 0;
        foreach (Sheet sheet in texts)
        {
            int index = 0;
            while (index < workbook.Sheets.Count && workbook.Sheets[index].Index != sheet.Index)
            {
                index++;
            }

            if (index == workbook.Sheets.Count)
            {
                continue;
            }

            Dictionary<string, int> shared = new(StringComparer.Ordinal);
            foreach (Cell cell in sheet.Rows.SelectMany(static row => row.Cells))
            {
                if (cell.Formula is not { } formula || !cell.Ref.IsAddressable)
                {
                    continue;
                }

                var at = new SheetCell(index, cell.Ref);
                switch (formula)
                {
                    case { Kind: FormulaKind.DataTable }:
                        refusals.Add(new RecalculationRefusal(
                            RecalcWarnings.ArrayNotCalculated, ["a data table"], At(at, workbook)));
                        break;

                    case { Fills: { } fills } when fills.From != cell.Ref:
                        refusals.Add(new RecalculationRefusal(
                            RecalcWarnings.ArrayNotCalculated, ["an array formula of a size that is not read"], At(at, workbook)));
                        break;

                    case { Fills: { } fills } when (all += CountOf(fills)) > MostFilled:
                        if (all - CountOf(fills) <= MostFilled)
                        {
                            refusals.Add(new RecalculationRefusal(
                                RecalcWarnings.ArrayNotCalculated,
                                ["array formulas that fill more than 1,000,000 cells together"],
                                At(at, workbook)));
                        }

                        break;

                    case { SharedIndex: { } key, Text: null or "" }:
                        if (shared.TryGetValue(key, out int first))
                        {
                            formulas.Add(new FormulaCell(at, null, first));
                        }
                        else
                        {
                            refusals.Add(new RecalculationRefusal(
                                RecalcWarnings.FormulaNotRead, [1], At(at, workbook)));
                        }

                        break;

                    default:
                        if (formula.SharedIndex is { } own)
                        {
                            shared[own] = formulas.Count;
                        }

                        CellRange? filled = formula.Kind is FormulaKind.Array
                            ? formula.Fills ?? new CellRange(cell.Ref, cell.Ref)
                            : null;
                        formulas.Add(new FormulaCell(at, formula.Text, null, filled, formula.IsDynamic));
                        break;
                }
            }
        }

        return formulas;
    }

    private static long CountOf(CellRange range) =>
        (long)(range.To.Row1 - range.From.Row1 + 1) * (range.To.Col1 - range.From.Col1 + 1);

    private static ReportLocation At(SheetCell at, WorkbookModel workbook) =>
        ReportLocation.ForCell(workbook.Sheets[at.SheetIndex].Name, at.Cell.ToA1());

    private static RecalculationRefusal Unavailable(string detail) =>
        new(RecalcWarnings.EngineUnavailable, [detail], Location: null);

    private static RecalculationRefusal Of(FormulaRefusal refusal, WorkbookModel workbook)
    {
        // The words of the parser quote the formula, and a report holds nothing of a cell (FS-09 §5).
        (string code, object[] arguments) = refusal.Kind switch
        {
            FormulaRefusalKind.ExternalReference =>
                (RecalcWarnings.AnotherWorkbookRead, [refusal.Count]),
            FormulaRefusalKind.CircularReference => (RecalcWarnings.CircularFormulas, []),
            FormulaRefusalKind.ArrayFormula =>
                (RecalcWarnings.ArrayNotCalculated, [refusal.Detail]),
            FormulaRefusalKind.UnresolvableName => (
                RecalcWarnings.NameNotRead,
                [refusal.Subject.Length > 0 ? $"'{refusal.Subject}'" : refusal.Detail, refusal.Count]),
            FormulaRefusalKind.ParserRejected => (RecalcWarnings.FormulaNotRead, [refusal.Count]),
            FormulaRefusalKind.StructuralLimit => (RecalcWarnings.FormulaTooLarge, [refusal.Count]),
            _ => (RecalcWarnings.NotCalculatedAsExcel, new object[] { refusal.Detail, refusal.Count }),
        };

        return new RecalculationRefusal(code, arguments, At(refusal.First, workbook), refusal.Count);
    }

    /// <summary>
    /// What the published profile does not hold: a function, or one of its forms. A function that can never be
    /// in it is said to be one (FS-11 §3.4), and a function is named once, whatever its forms.
    /// </summary>
    private static IEnumerable<RecalculationRefusal> OutsideProfile(
        IReadOnlyList<FormulaCall> calls,
        RecalcProfile profile,
        WorkbookModel workbook)
    {
        IReadOnlySet<string> published = profile.FunctionsInScope(RecalcProfile.StrictV1Scope);
        IEnumerable<(string What, FormulaCall Call)> outside =
            from call in calls
            let function = call.Call.Function
            let form = profile.OutsideForms(RecalcProfile.StrictV1Scope, call.Call)
            let what = profile.IsExcludedByDesign(function)
                ? $"the function {function}, whose result is not in the workbook"
                : !published.Contains(function)
                    ? $"the function {function}"
                    : form is null ? null : $"the function {function} with {form}"
            where what is not null
            select (what, call);

        return
            from one in outside
            group one.Call by one.What into same
            let count = same.Sum(static call => call.Count)
            select new RecalculationRefusal(
                RecalcWarnings.NotCalculatedAsExcel, [same.Key, count], At(same.First().First, workbook), count);
    }

    /// <summary>
    /// The workbook with the results in it. A cell keeps everything but its value, and a cell that an array
    /// formula fills and the file does not hold is added.
    /// </summary>
    private static WorkbookModel WithResults(WorkbookModel workbook, Dictionary<CellRef, CellValue>?[] results)
    {
        var sheets = new Sheet[workbook.Sheets.Count];
        for (int i = 0; i < sheets.Length; i++)
        {
            Sheet sheet = workbook.Sheets[i];
            sheets[i] = results[i] is { } values ? sheet with { Rows = WithResults(sheet.Rows, values) } : sheet;
        }

        return workbook with { Sheets = sheets };
    }

    private static List<Row> WithResults(IReadOnlyList<Row> rows, Dictionary<CellRef, CellValue> values)
    {
        List<Row> filled = new(rows.Count);
        foreach (Row row in rows)
        {
            Cell[]? cells = null;
            for (int i = 0; i < row.Cells.Count; i++)
            {
                Cell cell = row.Cells[i];
                if (values.Remove(cell.Ref, out CellValue? value))
                {
                    cells ??= [.. row.Cells];
                    cells[i] = cell with
                    {
                        Value = value,
                        SavedValue = cell.Value,
                        Formula = cell.Formula is { } formula ? formula with { HasCachedValue = true } : null,
                    };
                }
            }

            filled.Add(cells is null ? row : row with { Cells = cells });
        }

        return values.Count == 0 ? filled : WithMore(filled, values);
    }

    /// <summary>The rows with the values that stand in cells the file does not hold.</summary>
    private static List<Row> WithMore(List<Row> rows, Dictionary<CellRef, CellValue> values)
    {
        List<Row> all = new(rows.Count);
        int next = 0;
        foreach (IGrouping<int, KeyValuePair<CellRef, CellValue>> more in
            values.GroupBy(static one => one.Key.Row1).OrderBy(static row => row.Key))
        {
            while (next < rows.Count && rows[next].Index1 < more.Key)
            {
                all.Add(rows[next++]);
            }

            IEnumerable<Cell> added = more.Select(static one => new Cell(one.Key, one.Value, XfIndex: null, Formula: null) { SavedValue = CellValue.Blank.Instance });
            Row row = next < rows.Count && rows[next].Index1 == more.Key
                ? rows[next++]
                : new Row(
                    more.Key,
                    HeightPt: null,
                    Hidden: false,
                    CustomHeight: false,
                    StyleXf: 0,
                    CustomFormat: false,
                    OutlineLevel: 0,
                    []);
            all.Add(row with { Cells = [.. row.Cells.Concat(added).OrderBy(static cell => cell.Ref.Col1)] });
        }

        all.AddRange(rows.Skip(next));
        return all;
    }
}
