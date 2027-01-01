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

/// <summary>A cell's formula (FS-01 §4.5). What it is calculated with is FS-11.</summary>
/// <param name="Kind">Normal, shared, array or data table.</param>
/// <param name="HasCachedValue">
/// Whether the cell carried a <c>v</c>. When false the value is <see cref="CellValue.Blank"/>
/// and the occurrence is reported per FS-11 §2.2 (W6001).
/// </param>
/// <param name="Text">
/// The text, or <see langword="null"/>: a page is drawn from results, and a million texts buy nothing that
/// prints (§4.5 rule 1). Only the second reading of a workbook whose formulas are calculated keeps them.
/// </param>
public sealed record CellFormula(FormulaKind Kind, bool HasCachedValue, string? Text)
{
    /// <summary><c>f/@ref</c> of an array formula: the cells it fills. Kept with the text.</summary>
    public CellRange? Fills { get; init; }

    /// <summary><c>f/@si</c> of a shared formula: the cells it was filled into have it and no text.</summary>
    public string? SharedIndex { get; init; }

    /// <summary>Whether <c>c/@cm</c> marks an array formula as one that fills as many cells as it needs.</summary>
    public bool IsDynamic { get; init; }

    /// <summary>
    /// Whether the text calls a function whose result depends on the moment or on something that no reference names,
    /// such as <c>TODAY</c>, <c>RAND</c> or <c>INDIRECT</c> (FS-11 §2.4).
    /// </summary>
    public bool IsVolatile { get; init; }

    /// <summary>Whether the text refers to another workbook (FS-11 §2.4).</summary>
    public bool ReadsAnotherWorkbook { get; init; }
}
