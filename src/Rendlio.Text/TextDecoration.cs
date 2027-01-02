using Rendlio.Model;

namespace Rendlio.Text;

/// <summary>
/// What one styled run asks to have drawn over its glyphs — the <c>underline</c> and <c>strike</c>
/// members of FS-06 §6's run tuple, which FS-06 §8 is what reads.
/// </summary>
/// <remarks>
/// <para>
/// Not on <see cref="StyledRun"/>, and deliberately: FS-06 §6 places glyphs and needs neither of
/// them to do it, so the pair travels beside the shaped line instead of through it. What §8 then
/// draws from is what §6 handed back — <see cref="ShapedLine.RunAdvancesPt"/> for the span and
/// <see cref="ShapedLine.RunPlacements"/> for the size and baseline — which is the seam FS-06 §7's
/// last bullet names.
/// </para>
/// <para>
/// <see cref="UnderlineKind"/> is <c>Rendlio.Model</c>'s, the <c>ST_UnderlineValues</c> enum FS-01
/// §5/§6.4 already owns and the rich-text reader already produces. A second enum spelling one OOXML
/// token would be the thing <c>FontEnums.cs</c>'s own remark warns against: the same fact with two
/// encodings, and two readers free to disagree about which means what.
/// </para>
/// </remarks>
/// <param name="Underline">
/// Which of <c>ST_UnderlineValues</c> the run asks for. <see cref="UnderlineKind.None"/> — the
/// default, and what an absent <c>u</c> resolves to — draws no rule.
/// </param>
/// <param name="Strike">Whether the run asks for a strikethrough.</param>
public readonly record struct RunDecoration(UnderlineKind Underline, bool Strike)
{
    /// <summary>A run that asks for neither — <see cref="UnderlineKind.None"/> and no strike.</summary>
    /// <remarks>
    /// The same value as <see langword="default"/>, because <see cref="UnderlineKind.None"/> is the
    /// enum's zero and <see langword="false"/> is <see cref="bool"/>'s. Named so that a caller
    /// filling a list for an undecorated segment says what it means.
    /// </remarks>
    public static RunDecoration None => default;

    /// <summary>Whether this run has any decoration at all to draw.</summary>
    public bool Draws => Underline != UnderlineKind.None || Strike;
}

/// <summary>
/// The accounting underline of a cell, in the coordinates of the segment it is drawn with (FS-06 §8).
/// </summary>
/// <remarks>
/// The line is the cell's and not the text's. There is one, in the colour of the cell's font, whatever the runs of the text
/// ask for and however many lines they make, and a run that asks for it in another cell has none (measured). How far it
/// reaches and where it lies is FS-03's: this assembly knows no cell. The other underlines belong to their runs
/// (<see cref="RunDecoration"/>).
/// </remarks>
/// <param name="XPt">Its left end, in points. It may be negative: a centred text begins to the right of it.</param>
/// <param name="WidthPt">Its length.</param>
/// <param name="TopPt">Its upper edge.</param>
/// <param name="HeightPt">How high it is, and each of two.</param>
/// <param name="StepPt">How far below the top of the first of two lines the second begins; 0 for one line.</param>
/// <param name="Rgba">Its colour as <c>0xRRGGBBAA</c>.</param>
public readonly record struct CellUnderline(double XPt, double WidthPt, double TopPt, double HeightPt, double StepPt, uint Rgba)
{
    /// <summary>No line: it has no length, and a line that would paint nothing is not drawn.</summary>
    public static CellUnderline None => default;
}

/// <summary>
/// One visual line segment together with what FS-06 §8 is to draw over it: what each of its styled
/// runs asks for, and the accounting underline of the cell where this segment brings it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Decorations"/> is index-aligned with the styled runs the caller handed
/// <see cref="TextShaper"/> — the same order as <see cref="ShapedLine.RunAdvancesPt"/> and
/// <see cref="ShapedLine.RunPlacements"/>, and checked against their length at the boundary
/// (<see cref="TextDecorator"/>). That check is the whole of what stops the one mistake this shape
/// admits: a list that lost or gained an entry would decorate the wrong runs, silently and
/// plausibly.
/// </para>
/// </remarks>
/// <param name="Line">The shaped segment, as <see cref="TextShaper"/> returned it.</param>
/// <param name="Decorations">
/// What each styled run asks for, in the caller's own order. One entry per styled run, including
/// runs that shaped to nothing.
/// </param>
/// <param name="Underline">The accounting underline of the cell, or <see cref="CellUnderline.None"/>.</param>
public sealed record DecoratedSegment(
    ShapedLine Line,
    IReadOnlyList<RunDecoration> Decorations,
    CellUnderline Underline = default);
