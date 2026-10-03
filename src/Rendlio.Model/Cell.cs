namespace Rendlio.Model;

/// <summary>One cell of a sheet (FS-01 §4.1).</summary>
/// <param name="Ref">Where the cell is.</param>
/// <param name="Value">Its value — <see cref="CellValue.Blank"/> when it has none.</param>
/// <param name="XfIndex">
/// <c>@s</c>: the index into the cell-format table. The resolution order against row and column
/// defaults is FS-01 §6.2's.
/// </param>
/// <param name="Formula">
/// The cell's formula, or <see langword="null"/> when it holds a literal value (§4.5).
/// </param>
public sealed record Cell(CellRef Ref, CellValue Value, int XfIndex, CellFormula? Formula);
