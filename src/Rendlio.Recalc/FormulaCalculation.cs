using Rendlio.Model;

namespace Rendlio.Recalc;

/// <summary>A cell and the sheet it is on.</summary>
/// <param name="SheetIndex">The sheet, by its place in <see cref="WorkbookModel.Sheets"/>.</param>
/// <param name="Cell">The cell.</param>
public readonly record struct SheetCell(int SheetIndex, CellRef Cell);

/// <summary>One formula of a workbook, as the engine is given it (FS-11 §3).</summary>
/// <param name="At">Where it stands: the first cell of an array formula.</param>
/// <param name="Text">The text of <c>f</c>, or <see langword="null"/> for one that <paramref name="SharedWith"/> has.</param>
/// <param name="SharedWith">
/// The place in the list of the formula this one is a copy of, moved to its own cell. Always an earlier one.
/// </param>
/// <param name="Fills">The cells an array formula gives values to, or <see langword="null"/> for an ordinary one.</param>
/// <param name="IsDynamic">Whether an array formula fills as many cells as its result has.</param>
public sealed record FormulaCell(
    SheetCell At,
    string? Text,
    int? SharedWith = null,
    CellRange? Fills = null,
    bool IsDynamic = false);

/// <summary>Why a formula cannot be calculated: one row of FS-11 §3.3 each.</summary>
public enum FormulaRefusalKind
{
    /// <summary>The engine's parser does not read the formula.</summary>
    ParserRejected,

    /// <summary>A name, a table, a column or a sheet it reads is not there or cannot be read.</summary>
    UnresolvableName,

    /// <summary>It reads another workbook.</summary>
    ExternalReference,

    /// <summary>An array formula that is not calculated: a data table, or one of another size than saved.</summary>
    ArrayFormula,

    /// <summary>It is longer, deeper or has more arguments than the file format allows.</summary>
    StructuralLimit,

    /// <summary>It reads its own result.</summary>
    CircularReference,

    /// <summary>It holds something that is not known to be calculated as Excel does.</summary>
    UncertifiedForm,
}

/// <summary>Something found in the formulas of a workbook, with how often and where first.</summary>
/// <param name="Call">The function and what each argument is.</param>
/// <param name="Count">How many formulas hold it.</param>
/// <param name="First">The first of them.</param>
public sealed record FormulaCall(FunctionCall Call, int Count, SheetCell First);

/// <summary>A reason not to calculate the workbook, with how often it was met and where first.</summary>
/// <param name="Kind">Which of FS-11 §3.3's rows.</param>
/// <param name="Subject">The name, the table or the sheet it is about. Empty where there is none.</param>
/// <param name="Detail">The reason in words. For a message of ours and not for a report: a parser quotes.</param>
/// <param name="Count">How many formulas have it.</param>
/// <param name="First">The first of them.</param>
public sealed record FormulaRefusal(
    FormulaRefusalKind Kind,
    string Subject,
    string Detail,
    int Count,
    SheetCell First);

/// <summary>What the formulas of a workbook are made of, before any of them is calculated.</summary>
/// <param name="Cells">How many cells get a result.</param>
/// <param name="Calls">Every call in every form of its arguments, for the published profile to be asked.</param>
/// <param name="Refusals">Everything the engine cannot calculate as Excel does. Empty when it can all.</param>
public sealed record FormulaFacts(
    int Cells,
    IReadOnlyList<FormulaCall> Calls,
    IReadOnlyList<FormulaRefusal> Refusals);

/// <summary>One result.</summary>
/// <param name="At">The cell.</param>
/// <param name="Value">What it holds now. Never empty: a formula that finds an empty cell gives 0.</param>
public readonly record struct CalculatedCell(SheetCell At, EngineValue Value);

/// <summary>
/// What <c>TEXT</c> gives for a value: a text, or an error for a day that Excel does not have.
/// </summary>
/// <param name="value">A number, or a text that is none.</param>
/// <param name="format">The number format.</param>
/// <returns>
/// The result, or <see langword="null"/> where Excel's is not known. The workbook is refused then.
/// </returns>
/// <remarks>
/// The engine asks for it: the texts of the cells are written by a library of their own, which this
/// assembly does not know, and <c>TEXT</c> writes the same ones.
/// </remarks>
public delegate EngineValue? TextFunction(EngineValue value, string format);

/// <summary>
/// The formulas of one workbook in an engine: first <see cref="Facts"/>, then the results, a batch at a time.
/// </summary>
/// <remarks>
/// No result counts before the last one is there. A page shows all of them or none (FS-11 §1 constraint 2),
/// so a caller holds them until <see cref="Calculate"/> has nothing more.
/// </remarks>
public interface IFormulaCalculation : IDisposable
{
    /// <summary>What the formulas are made of.</summary>
    public FormulaFacts Facts { get; }

    /// <summary>Calculates the next formulas, each after those it reads.</summary>
    /// <param name="formulas">How many at most.</param>
    /// <param name="text">What <c>TEXT</c> gives.</param>
    /// <returns>Their results, and an empty list once all are calculated.</returns>
    /// <exception cref="RecalcEngineException">
    /// Excel's answer is out of reach for the values that came up, which
    /// <see cref="RecalcEngineException.Refused"/> says, or the engine faulted.
    /// </exception>
    public IReadOnlyList<CalculatedCell> Calculate(int formulas, TextFunction text);
}
