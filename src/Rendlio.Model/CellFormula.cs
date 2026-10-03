namespace Rendlio.Model;

/// <summary>
/// What kind of formula a cell carries (FS-01 §4.5 rule 1), from <c>c/f/@t</c>. The kind is
/// recorded; none of the four changes how a cached value renders at M1.
/// </summary>
public enum FormulaKind
{
    /// <summary>An ordinary formula. The default: any <c>@t</c> outside the other three.</summary>
    Normal,

    /// <summary>
    /// <c>@t="shared"</c>. The <c>@si</c> group and the master's <c>@ref</c> are discarded —
    /// cached rendering reads each cell's own <c>v</c>, so neither is needed (§4.5 rule 2).
    /// </summary>
    Shared,

    /// <summary><c>@t="array"</c>. Every cell in the <c>@ref</c> range carries its own <c>v</c>.</summary>
    Array,

    /// <summary><c>@t="dataTable"</c>.</summary>
    DataTable,
}

/// <summary>
/// A cell's formula, recorded but never evaluated at M1 (FS-01 §4.5; recalculation is FS-11).
/// </summary>
/// <param name="Kind">Normal, shared, array or data table.</param>
/// <param name="HasCachedValue">
/// Whether the cell carried a <c>v</c>. When false the value is <see cref="CellValue.Blank"/>
/// and the occurrence is reported per FS-11 §2.2 (W6001).
/// </param>
/// <param name="Text">
/// The formula text — retained only when recalculation is requested (M4). M1 always stores
/// <see langword="null"/> (§4.5 rule 1), because a million retained strings buy nothing that
/// renders.
/// </param>
public sealed record CellFormula(FormulaKind Kind, bool HasCachedValue, string? Text);
