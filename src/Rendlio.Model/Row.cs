namespace Rendlio.Model;

/// <summary>One row of a sheet (FS-01 §4.1).</summary>
/// <param name="Index1">The row number, 1-based.</param>
/// <param name="HeightPt">
/// <c>@ht</c> in points, or <see langword="null"/> when the row states none and the sheet default
/// applies (FS-00 §6: row heights are stored directly in points).
/// </param>
/// <param name="Hidden"><c>@hidden</c>: the row is not displayed and prints nothing.</param>
/// <param name="CustomHeight"><c>@customHeight</c>: the height was set by the user, not derived.</param>
/// <param name="StyleXf"><c>@s</c>: the row's default cell format index.</param>
/// <param name="CustomFormat">
/// <c>@customFormat</c>: whether <paramref name="StyleXf"/> applies at all, and then to the places of
/// the row that have no cell (FS-01 §6.2 owns the precedence).
/// </param>
/// <param name="OutlineLevel"><c>@outlineLevel</c>: grouping depth, 0 when ungrouped.</param>
/// <param name="Cells">The cells that exist, sparse and ascending by column.</param>
public sealed record Row(
    int Index1,
    double? HeightPt,
    bool Hidden,
    bool CustomHeight,
    int StyleXf,
    bool CustomFormat,
    int OutlineLevel,
    IReadOnlyList<Cell> Cells)
{
    /// <summary>
    /// How many of <c>row/@thickTop</c> and <c>row/@thickBot</c> are set: the medium, thick or double lines
    /// above and below the row that Excel made room for.
    /// </summary>
    public int ThickEdges { get; init; }
}
