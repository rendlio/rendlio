using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What conditional formatting paints on a sheet, as much of it as FS-03 §4.2(d) needs: the
/// bounding rectangle of the cells an evaluated CF rule "currently applies a fill, border, icon,
/// or data bar to".
/// </summary>
/// <remarks>
/// <para>
/// <b>A seam, not a model.</b> FS-04 owns the evaluation and the resolved-facet record it produces;
/// nothing here names a facet, a rule or a dxf, so this interface cannot become a second
/// description of FS-04's output. It asks one question, in the shape §4.2 consumes the answer:
/// used-range trimming unions rectangles, so a rectangle is the whole of what (d) contributes.
/// </para>
/// <para>
/// <b>Bounds rather than a per-cell predicate</b>, deliberately. A CF rule's <c>sqref</c> covers
/// cells that have no <c>c</c> element at all — <c>containsBlanks</c> is the plain case — so a
/// predicate asked once per cell in <c>sheetData</c> could never reach the cells that make (d)
/// differ from (a) and (b), and a seam shaped that way would bake the omission in before FS-04
/// arrives to fill it.
/// </para>
/// <para>
/// <b>It ships empty, and that is not a stub.</b> FS-04 §4 computes a rule's statistics "over the
/// union of that rule's ranges, <em>intersected with the sheet's used range</em>", so §4.2(d) and
/// FS-04 are mutually referential: the used range this module computes is an input to the
/// evaluation whose output (d) reads. <see cref="NoConditionalFormatFacets"/> is the fixed point to
/// start from — the range a workbook has before any rule is evaluated — and the front that lands
/// FS-04's record wires the real implementation in behind this same call.
/// </para>
/// <para>
/// <b>That front has since landed.</b> <see cref="CfEvaluator.Evaluate(CellRef)"/> answers per cell and
/// <see cref="CfResolvedFacets.AppliesVisibleFormatting"/> is exactly (d)'s question, so an
/// implementation of this seam is now a named follow-up rather than a hypothetical one. It is not a
/// wiring change: the mutual reference above is its whole substance, and which of the two passes
/// runs first — or what fixed point they meet at — is a decision FS-03 §4.2 and FS-04 §4 have to
/// take together. A second reason it is not mechanical: a rule's <c>sqref</c> may be a whole column
/// (FS-04 raises W2509 for one), so an implementation that asked <see cref="CfEvaluator.Evaluate(CellRef)"/>
/// once per covered cell would walk 1 048 576 of them per rule. Until that is settled this stays at
/// the fixed point, which loses nothing a measurement could not add back.
/// </para>
/// </remarks>
internal interface IConditionalFormatFacets
{
    /// <summary>
    /// The bounding rectangle of every cell on <paramref name="sheet"/> that an evaluated CF rule
    /// currently paints a fill, border, icon or data bar on.
    /// </summary>
    /// <param name="sheet">The sheet, as FS-03 §4.2 is working on it.</param>
    /// <returns>
    /// The rectangle with its corners ordered — <see cref="CellRange.From"/> the top-left, as every
    /// range the model carries has them (FS-01 §4.6, §4.7) — or <see langword="null"/> when
    /// conditional formatting paints nothing on this sheet, which is also what an unevaluated
    /// workbook answers.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    public CellRange? PaintedBounds(Sheet sheet);
}

/// <summary>
/// The facets of a workbook whose conditional formatting has not been evaluated: none, on every
/// sheet.
/// </summary>
/// <remarks>
/// The default this milestone's layout runs against, and the control every §4.2 assertion about
/// (a), (b) and (c) is taken with — a sheet whose used range moves when the CF seam is swapped is
/// a sheet whose (d) contribution is doing something, which is exactly the thing a later child has
/// to be able to show.
/// </remarks>
internal sealed class NoConditionalFormatFacets : IConditionalFormatFacets
{
    /// <summary>The shared instance; the type carries no state.</summary>
    internal static NoConditionalFormatFacets Instance { get; } = new();

    private NoConditionalFormatFacets()
    {
    }

    /// <inheritdoc/>
    public CellRange? PaintedBounds(Sheet sheet)
    {
        // Guarded even though the answer never depends on it: the argument contract is the
        // interface's, and a null reaching a real implementation through a seam that had tolerated
        // one here would fail there instead, in the child that did nothing wrong.
        ArgumentNullException.ThrowIfNull(sheet);
        return null;
    }
}
