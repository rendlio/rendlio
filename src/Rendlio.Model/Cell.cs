namespace Rendlio.Model;

/// <summary>One cell of a sheet (FS-01 §4.1).</summary>
/// <param name="Ref">Where the cell is.</param>
/// <param name="Value">Its value — <see cref="CellValue.Blank"/> when it has none.</param>
/// <param name="XfIndex">
/// <c>@s</c>: the index into the cell-format table, or <see langword="null"/> when the cell
/// states none.
/// </param>
/// <param name="Formula">
/// The cell's formula, or <see langword="null"/> when it holds a literal value (§4.5).
/// </param>
/// <remarks>
/// <para><see cref="XfIndex"/> is nullable because FS-01 §6.2's <c>s(cell)</c> turns on presence:
/// "cell.@s <b>if present</b>", and only otherwise the row's or the column's. The schema's own
/// default for <c>c/@s</c> is 0, so an explicit <c>s="0"</c> carries the same <em>value</em> as an
/// absent attribute and only presence separates a cell that asks for format 0 from one that
/// inherits its row's or column's (FS-01 OPEN-28). Resolve it through
/// <see cref="StyleTable.StyleIndexFor"/> rather than reading it directly.</para>
/// </remarks>
public sealed record Cell(CellRef Ref, CellValue Value, int? XfIndex, CellFormula? Formula)
{
    /// <summary>What the file holds for a cell whose <see cref="Value"/> was calculated, else <see langword="null"/>.</summary>
    /// <remarks>Excel fits the rows when it reads the file, before it calculates, and does not fit them again (FS-03 §3.2).</remarks>
    public CellValue? SavedValue { get; init; }
}
