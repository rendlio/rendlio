namespace Rendlio.Model;

/// <summary>One cell of a sheet (FS-01 §4.1).</summary>
/// <param name="Ref">Where the cell is.</param>
/// <param name="Value">Its value — <see cref="CellValue.Blank"/> when it has none.</param>
/// <param name="XfIndex">
/// <c>@s</c>: the index into the cell-format table, 0 for a cell that the file holds without one.
/// <see langword="null"/> stands for a place the file has no cell at, and for nothing else.
/// </param>
/// <param name="Formula">
/// The cell's formula, or <see langword="null"/> when it holds a literal value (§4.5).
/// </param>
/// <remarks>
/// <para>In a formatted row or column a cell of the file keeps its own format, and that is 0 when it
/// states no <c>@s</c>: Excel makes no difference between <c>&lt;c r="A1"/&gt;</c> and
/// <c>&lt;c r="A1" s="0"/&gt;</c> (FS-01 §6.2, measured). Only a place without a cell takes the format of
/// its row or column, and a pass that asks for that one builds a cell with <see langword="null"/> here
/// and resolves it through <see cref="StyleTable.StyleIndexFor"/>.</para>
/// </remarks>
public sealed record Cell(CellRef Ref, CellValue Value, int? XfIndex, CellFormula? Formula)
{
    /// <summary>What the file holds for a cell whose <see cref="Value"/> was calculated, else <see langword="null"/>.</summary>
    /// <remarks>
    /// Excel fits the rows that its window shows before it calculates, to this, and does not fit them again. Those below are
    /// fitted afterwards, to <see cref="Value"/> (FS-03 §3.2).
    /// </remarks>
    public CellValue? SavedValue { get; init; }
}
