using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One sheet's <b>effective fill</b>, cell by cell: the colour FS-03 §12's layer 3 paints
/// (<see cref="ColorAt"/>), and §7's suppression rule (b) — "either adjacent cell has an effective
/// fill" — read off the same resolution (<see cref="At"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>One resolution, and the predicate is derived from the colour rather than beside it.</b> §7's
/// rule (b) exists because "fills paint over gridlines anyway … suppressing avoids hairline bleed at
/// fill boundaries", so the cell it must answer <see langword="true"/> for is exactly the cell layer
/// 3 lays ink down on. While layer 3 was unwritten this type answered the predicate alone, on the
/// argument that a resolver returning a colour would be a second producer of the fill layer; the
/// layer now exists and consumes this one, so the colour is the primary answer and the predicate is
/// <c>ColorAt(…) is not null</c>. A gridline can no longer be suppressed under a cell that paints
/// nothing, nor survive under one that paints.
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
/// anything on the page — and FS-03 <b>OPEN-20</b> is open on one arm of it (a
/// <c>gradientFill</c> states no <c>patternType</c>, so §4.2(b)'s wording neither includes nor
/// excludes one). A second spelling here would let a ruling on that row move §4.2 and leave §7
/// behind, which is the one failure mode a shared predicate cannot have. <see cref="ColorAt"/> is
/// gated on it for that reason and does not re-decide it: what the record <em>is</em> once it does
/// paint is FS-01 §6.5's <see cref="Fill.M1Solid"/>, and the two questions stay apart.
/// </para>
/// <para>
/// <b>Per cell, merged or not.</b> A merged range shows the fill of its first cell (FS-03 §8.9), and
/// both layers that ask about a member ask about that cell (<see cref="GridlinePage"/>,
/// <see cref="CellFillLayer"/>).
/// </para>
/// <para>
/// <b>A rule's fill is the cell's fill.</b> FS-04 §6 composes what the rules state of a fill over the
/// cell's own (<see cref="CfComposition.FillOver"/>); a colour scale states the colour. So the colour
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
    /// <see langword="true"/> when the fill FS-01 §6.2 resolves for the cell paints at M1;
    /// <see langword="false"/> for a reference outside FS-01 §4.2's addressable grid, which states
    /// nothing and therefore fills nothing.
    /// </returns>
    internal bool At(CellRef cell) => ColorAt(cell) is not null;

    /// <summary>
    /// The single opaque sRGB colour FS-03 §12's layer 3 paints over one cell's rect, or
    /// <see langword="null"/> when the cell's effective fill paints nothing.
    /// </summary>
    /// <param name="cell">The cell; may name a cell the sheet states nothing for, or none at all.</param>
    /// <returns>
    /// The colour, or <see langword="null"/> for a cell whose effective fill is
    /// <see cref="PatternType.None"/>, whose <c>gradientFill</c> declares no usable stop, or whose
    /// reference is outside FS-01 §4.2's addressable grid.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>What a non-solid pattern paints is FS-01 §6.5's, not a reading taken here.</b> §6.5 gives
    /// every one of its nineteen <c>ST_PatternType</c> values an M1 treatment and every
    /// <c>gradientFill</c> a midpoint solid, and the model computes both into
    /// <see cref="Fill.M1Solid"/> before layout ever sees the record — so the fill this layer is
    /// handed is already one colour, and there is no rasterisation rule for this module to invent or
    /// to file an OPEN row against. The approximation the other seventeen patterns and every
    /// gradient are is <em>reported where it is decided</em> (FS-00 §3 R2), by the reader that built
    /// the record: <c>Rendlio.Ooxml.FillReader</c> writes <b>W2003</b> and <b>W2004</b> with an
    /// <c>approximated</c> occurrence of <c>F-STY-fills-pattern</c> / <c>F-STY-fills-gradient</c>
    /// once per selectable record. A second entry here would double-count one deviation, and a
    /// silent paint would be the approximation the project forbids; neither happens.
    /// </para>
    /// <para>
    /// A slot past the <c>fills</c> table is <see cref="PrintRegions.StatesAFill"/>'s
    /// <see langword="false"/> and never indexes the list — the range check is that method's, and
    /// this one runs only after it has passed.
    /// </para>
    /// </remarks>
    internal Rgba? ColorAt(CellRef cell)
    {
        if (!cell.IsAddressable)
        {
            return null;
        }

        int fillId = _styles.Resolve(_ladder.IndexAt(cell)).FillId;
        Fill own = Stated(fillId);

        // Excel goes by the record and not by what it says: the same fill written a second time is the cell's own.
        if (_tables.At(cell)?.Fill is Fill table && table != Fill.None && fillId == _normalFill)
        {
            own = table;
        }

        return CfComposition.FillOver(own, _facets.For(_sheet, cell)).M1Solid;
    }

    private Fill Stated(int fillId) => PrintRegions.StatesAFill(_styles, fillId) ? _styles.Fills[fillId] : Fill.None;
}
