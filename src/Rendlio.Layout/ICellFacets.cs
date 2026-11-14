using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What conditional formatting decided about <em>one cell</em> — the seam FS-03 §9.1's gather reads
/// a CF border through.
/// </summary>
/// <remarks>
/// <para>
/// <b>A seam, not a model, and the record is FS-04's.</b> §9.1 resolves an edge "after FS-01 style
/// resolution, FS-04 CF borders, and merge perimeter mapping", so the border pass has to be able to
/// see a CF border; FS-04 already publishes the record that carries one
/// (<see cref="CfResolvedFacets"/>, whose own remarks name §9.1 among its consumers) and the values
/// already compose through <see cref="CfComposition.Compose"/>. Nothing is declared here except the
/// question, in the shape §9.1 consumes the answer.
/// </para>
/// <para>
/// <b>Per cell, where <see cref="IConditionalFormatFacets"/> is per sheet</b> — two seams because
/// they are two questions. §4.2(d) unions rectangles, so a rectangle is the whole of what it needs
/// and that seam's own remarks argue against a per-cell predicate; §9.1 ranks one edge against its
/// neighbour and can only do that cell by cell. Neither seam can answer the other's question.
/// </para>
/// <para>
/// <b>The engine wires the fixed point, deliberately.</b> <see cref="NoCellFacets"/> is what
/// <see cref="LayoutEngine"/> passes today. FS-04's evaluation is reachable —
/// <see cref="CfEvaluator.Evaluate(CellRef)"/> answers exactly this — but calling it once per cell
/// of every page would spend FS-04 §8's per-sheet evaluation budget a second time, on a pass that
/// §12 runs per page, and which pass owns that spend is the §12 assembly child's to settle rather
/// than this one's. So the seam ships real and empty: the composition below runs, and the only
/// implementation in the assembly says "no rule claimed anything".
/// </para>
/// </remarks>
internal interface ICellFacets
{
    /// <summary>
    /// What the sheet's evaluated conditional formatting decided about one cell.
    /// </summary>
    /// <param name="sheet">The sheet the cell is on.</param>
    /// <param name="cell">The cell.</param>
    /// <returns>
    /// The resolved facets, or <see cref="CfResolvedFacets.None"/> when no rule covers the cell —
    /// which is also what a workbook whose rules have not been evaluated answers everywhere.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    public CfResolvedFacets For(Sheet sheet, CellRef cell);
}

/// <summary>
/// The per-cell facets of a workbook whose conditional formatting has not been evaluated: none, on
/// every cell of every sheet.
/// </summary>
/// <remarks>
/// The fixed point <see cref="NoConditionalFormatFacets"/> is for the sheet-level seam, for the same
/// reason and with the same use: it is the honest answer for a caller that has no evaluation to
/// offer, and it is the control arm an assertion about a CF border is taken against — a border that
/// moves when the seam is swapped is a border conditional formatting is doing something to.
/// </remarks>
internal sealed class NoCellFacets : ICellFacets
{
    /// <summary>The shared instance; the type carries no state.</summary>
    internal static NoCellFacets Instance { get; } = new();

    private NoCellFacets()
    {
    }

    /// <inheritdoc/>
    public CfResolvedFacets For(Sheet sheet, CellRef cell)
    {
        // Guarded even though the answer never depends on it: the argument contract is the
        // interface's, and a null tolerated here would fail inside a real implementation instead,
        // in the child that did nothing wrong. NoConditionalFormatFacets says the same.
        ArgumentNullException.ThrowIfNull(sheet);
        return CfResolvedFacets.None;
    }
}
