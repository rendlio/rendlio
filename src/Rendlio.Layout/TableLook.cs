using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>A rectangle of cells that a table style dresses: a table, or a pivot table (FS-01 §6.9, §6.11).</summary>
internal interface IStyledRange
{
    /// <summary>The rectangle.</summary>
    public CellRange Range { get; }

    /// <summary>What the style makes of one cell.</summary>
    /// <param name="cell">A cell of the rectangle.</param>
    /// <returns>The look, always the same object for cells that lie alike.</returns>
    public TableLook At(CellRef cell);
}

/// <summary>What a table's style makes of one of its cells, before the cell's own format has its say.</summary>
/// <param name="Font">What it says of the font, property by property; <see cref="DxfFont.None"/> for nothing.</param>
/// <param name="Fill">The fill, <see cref="Rendlio.Model.Fill.None"/> for none.</param>
/// <param name="Left">The line on the cell's left edge, <see cref="BorderEdge.None"/> for none.</param>
/// <param name="Right">The one on its right edge.</param>
/// <param name="Top">The one on its top edge.</param>
/// <param name="Bottom">The one on its bottom edge.</param>
internal sealed record TableLook(
    DxfFont Font,
    Fill Fill,
    BorderEdge Left,
    BorderEdge Right,
    BorderEdge Top,
    BorderEdge Bottom)
{
    /// <summary>Which of the four are lines of <c>table/@tableBorderDxfId</c>: these lie over the cell's own.</summary>
    internal CellSides Framed { get; init; }

    /// <summary>
    /// On which of the left and the top the line is the end of the cell before, and this one says nothing of its own there:
    /// a page that begins with this cell does not show it.
    /// </summary>
    internal CellSides Borrowed { get; init; }

    /// <summary>One part's font over what the parts before it come to.</summary>
    /// <param name="under">What they come to.</param>
    /// <param name="over">The part's.</param>
    /// <returns>Both, property by property.</returns>
    internal static DxfFont Over(DxfFont under, DxfFont over) => new(
        over.Name ?? under.Name,
        over.SizePt ?? under.SizePt,
        over.Bold ?? under.Bold,
        over.Italic ?? under.Italic,
        over.Underline ?? under.Underline,
        over.Strike ?? under.Strike,
        over.VertAlign ?? under.VertAlign,
        over.Color ?? under.Color,
        over.Name is null ? under.Family : over.Family,
        over.Name is null ? under.Charset : over.Charset,
        over.Name is null ? under.Scheme : over.Scheme);

    /// <summary>One part's fill over what the parts before it come to: the pattern and its two colours one at a time.</summary>
    /// <remarks>
    /// One that takes the pattern away leaves the colours, and a later part that names a pattern shows them (measured,
    /// sheet <c>Fills</c>).
    /// </remarks>
    internal static DxfFill Over(DxfFill? under, DxfFill over) =>
        under is null || over.Gradient is not null
            ? over
            : new DxfFill(
                over.Pattern ?? (under.Pattern is PatternType.None ? null : under.Pattern),
                over.Foreground ?? under.Foreground,
                over.Background ?? under.Background);

    /// <summary>The fill of a cell that the parts come to: a solid one is the colour behind the pattern.</summary>
    internal static Fill Painted(DxfFill? fill) => fill switch
    {
        null or { Pattern: PatternType.None } => Fill.None,
        { Gradient: Fill.Gradient gradient } => gradient,
        { Pattern: null or PatternType.Solid } => new Fill.Pattern(PatternType.Solid, fill.Background ?? Rgba.White, Rgba.White),
        { Pattern: PatternType hatch } => new Fill.Pattern(hatch, fill.Foreground ?? Rgba.Black, fill.Background ?? Rgba.White),
    };

    /// <summary>The side on which the cell across an edge has it.</summary>
    /// <param name="side">The side of this cell.</param>
    /// <returns>The side of the other.</returns>
    internal static CellSides Opposite(CellSides side) => side switch
    {
        CellSides.Left => CellSides.Right,
        CellSides.Right => CellSides.Left,
        CellSides.Top => CellSides.Bottom,
        _ => CellSides.Top,
    };

    /// <summary>What a part's format says of one side of a cell that it covers.</summary>
    /// <param name="border">The lines of the format.</param>
    /// <param name="side">The side.</param>
    /// <param name="goesOn">Whether the part's rectangle goes on across that side, so that its inner line stands there.</param>
    /// <returns><see langword="null"/> when it says nothing.</returns>
    internal static BorderEdge? EdgeOf(DxfBorder border, CellSides side, bool goesOn) => side switch
    {
        CellSides.Left => goesOn ? border.Vertical : border.Left,
        CellSides.Right => goesOn ? border.Vertical : border.Right,
        CellSides.Top => goesOn ? border.Horizontal : border.Top,
        _ => goesOn ? border.Horizontal : border.Bottom,
    };
}
