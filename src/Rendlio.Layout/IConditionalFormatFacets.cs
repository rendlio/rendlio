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
/// <b>Two implementations, and the pair is the test.</b> <see cref="CfPaintedBounds"/> is FS-04's
/// evaluation read through <see cref="CfResolvedFacets.AppliesVisibleFormatting"/>, which is exactly
/// (d)'s question; <see cref="NoConditionalFormatFacets"/> is the fixed point a workbook has before
/// any rule is evaluated. A sheet whose used range moves when the two are swapped is a sheet whose
/// (d) contribution is doing something — <c>LAY/used-range-cf</c> is the fixture that shows one.
/// </para>
/// <para>
/// <b>The mutual reference this seam shipped empty for turned out not to be one.</b> FS-04 §4
/// computes a rule's statistics "over the union of that rule's ranges, <em>intersected with the
/// sheet's used range</em>", and it now names which used range: FS-01 §3's, the extent the sheet's
/// cells span, "and not FS-03 §4.2's trimmed print range, whose clause (d) counts a cell as
/// significant when an evaluated CF rule formats it and would therefore define a rule's domain in
/// terms of its own output". That sentence landed <em>after</em> this file did. Evaluation is
/// therefore a pure function of the model, (d) reads its output, and neither pass waits on the
/// other. What was genuinely unstated is a different question — which cells (d) is evaluated over,
/// given that a rule's <c>sqref</c> may be a whole column (FS-04's W2509 names the shape) — and that
/// is <b>FS-03 OPEN-23</b>, answered in <see cref="CfPaintedBounds"/> and in FS-03's Open-decisions
/// table.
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
/// The control every §4.2 assertion about (a), (b) and (c) is taken with — a sheet whose used range
/// moves when the CF seam is swapped for <see cref="CfPaintedBounds"/> is a sheet whose (d)
/// contribution is doing something, and that A/B is what <c>LAY/used-range-cf</c> asserts. It is
/// also the honest answer for a caller that has no evaluation to offer: a sheet stating no
/// <c>conditionalFormatting</c> at all, or a stage running before FS-04's rules are collected.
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
