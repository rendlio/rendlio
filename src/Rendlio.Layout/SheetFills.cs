using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One sheet's <b>effective fill</b>, cell by cell: what FS-03 §12's layer 3 paints
/// (<see cref="FillAt"/>), and §7's suppression rule (b) — "either adjacent cell has an effective
/// fill" — read off the same resolution (<see cref="At"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>One resolution, and the predicate is derived from the fill rather than beside it.</b> §7's
/// rule (b) exists because "fills paint over gridlines anyway … suppressing avoids hairline bleed at
/// fill boundaries", so the cell it must answer <see langword="true"/> for is exactly the cell layer
/// 3 lays ink down on. A gridline is not suppressed under a cell that paints nothing, nor does it
/// survive under one that paints.
/// </para>
/// <para>
/// <b>"Effective" is FS-01 §6.2's, so the ladder is <see cref="CellStyleLadder"/>'s.</b> A fill
/// declared on <c>cols/col/@style</c> or on a <c>row</c> with <c>@customFormat</c> is part of a
/// cell's effective format and paints over the gridline exactly like one on the cell's own
/// <c>@s</c>. That is the one difference from FS-03 §4.2(b), whose carve-out is normative and
/// deliberate ("row/column default styles do NOT make their cells significant") and which
/// <see cref="PrintRegions"/> therefore reads off the cell's own <c>@s</c> alone: §4.2 is asking
/// which cells extend the printed rectangle and §7 is asking where ink lands, and the two questions
/// take different answers from the same table.
/// </para>
/// <para>
/// <b>Whether a fill paints at all is <see cref="PrintRegions.StatesAFill"/>'s, and deliberately
/// so.</b> Both sections hang on the same sub-question — does this <c>fills/fill</c> record put
/// anything on the page — and a second spelling here would let the two come apart.
/// </para>
/// <para>
/// <b>Per cell, merged or not.</b> A merged range shows the fill of its first cell (FS-03 §8.9), and
/// both layers that ask about a member ask about that cell (<see cref="GridlinePage"/>,
/// <see cref="CellFillLayer"/>).
/// </para>
/// <para>
/// <b>A rule's fill is the cell's fill.</b> FS-04 §6 composes what the rules state of a fill over the
/// cell's own (<see cref="CfComposition.FillOver"/>); a colour scale states the colour. So the fill
/// here is the composed one, layer 3 paints it once, and §7's rule (b) follows it: Excel's own
/// export draws no gridline round a cell a rule fills or a colour scale colours, and draws the ones
/// round a cell that holds a data bar. A merged range has the facets of its anchor, for that is the
/// cell whose fill is asked for.
/// </para>
/// <para>
/// <b>Under the cell's own lies the one of its table's style</b> (FS-01 §6.9): a cell of a table, in the file or not,
/// that has the Normal style's fill, none as a rule, shows the table's, and one with any other shows its own, white too.
/// </para>
/// </remarks>
internal sealed class SheetFills
{
    private readonly Sheet _sheet;
    private readonly StyleTable _styles;
    private readonly ICellFacets _facets;
    private readonly CellStyleLadder _ladder;
    private readonly SheetTables _tables;
    private readonly int _normalFill;

    /// <summary>Builds the resolver over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="facets">
    /// What the sheet's conditional formatting decided per cell; <see langword="null"/> for a sheet
    /// that states none.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sheet"/> or <paramref name="styles"/> is <see langword="null"/>.
    /// </exception>
    internal SheetFills(Sheet sheet, StyleTable styles, ICellFacets? facets = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        _sheet = sheet;
        _styles = styles;
        _facets = facets ?? NoCellFacets.Instance;
        _ladder = new CellStyleLadder(sheet);
        _tables = SheetTables.Of(sheet, styles);
        _normalFill = SheetTables.NormalOf(styles).FillId;
    }

    /// <summary>Whether one cell's effective format, or a rule over it, states a fill that paints something.</summary>
    /// <param name="cell">The cell; may name a cell the sheet states nothing for, or none at all.</param>
    /// <returns>
    /// <see langword="true"/> when the fill FS-01 §6.2 resolves for the cell paints;
    /// <see langword="false"/> for a reference outside FS-01 §4.2's addressable grid, which states
    /// nothing and therefore fills nothing.
    /// </returns>
    internal bool At(CellRef cell) => FillAt(cell).Paints;

    /// <summary>What FS-03 §12's layer 3 paints over one cell.</summary>
    /// <param name="cell">The cell; may name a cell the sheet states nothing for, or none at all.</param>
    /// <returns>
    /// The fill, a rule's laid over the cell's own. One that does not paint
    /// (<see cref="Fill.Paints"/>) for a cell without a fill, for one whose fill is a slot past the
    /// <c>fills</c> table, and for a reference outside FS-01 §4.2's addressable grid.
    /// </returns>
    internal Fill FillAt(CellRef cell)
    {
        if (!cell.IsAddressable)
        {
            return Fill.None;
        }

        int fillId = _styles.Resolve(_ladder.IndexAt(cell)).FillId;
        Fill own = Stated(fillId);

        // Excel goes by the record and not by what it says: the same fill written a second time is the cell's own.
        if (_tables.At(cell)?.Fill is Fill table && table != Fill.None && fillId == _normalFill)
        {
            own = table;
        }

        return CfComposition.FillOver(own, _facets.For(_sheet, cell));
    }

    private Fill Stated(int fillId) => PrintRegions.StatesAFill(_styles, fillId) ? _styles.Fills[fillId] : Fill.None;
}
