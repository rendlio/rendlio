using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One sheet's <b>effective fill</b> question, cell by cell — FS-03 §7's suppression rule (b),
/// "either adjacent cell has an effective fill".
/// </summary>
/// <remarks>
/// <para>
/// <b>A predicate, not a colour.</b> §7 asks only whether the neighbour has a fill; which colour it
/// paints is layer 3's, and a resolver that answered with one would be a second producer of the
/// cell-fill layer. So the answer is a <see langword="bool"/> and nothing downstream of it can drift
/// from what layer 3 will paint.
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
/// behind, which is the one failure mode a shared predicate cannot have.
/// </para>
/// <para>
/// <b>No merge mapping — FS-03 OPEN-33 half (ii).</b> §8.9 says "the anchor's effective fill paints
/// the whole union rect", which is a statement about what layer 3 <em>paints</em>; §7 asks what a
/// cell <em>has</em>, and FS-01 §6.2 answers that per cell. Read as written, a member of a merged
/// range whose own effective format states no fill does not suppress the gridline beside it — which
/// for a range formatted through the Excel UI, where every member carries the anchor's <c>@s</c>
/// (FS-03 OPEN-29's own note), is the same answer either way. The reading is filed rather than
/// inferred quietly; the row's discovery task is in FS-03's Open-decisions table. Half (i) of that
/// row is closed: §8.9 states the interior-gridline rule in so many words, and
/// <see cref="GridlinePage"/> now applies it — so this predicate is asked only of edges a merged
/// range has not already taken out.
/// </para>
/// <para>
/// <b>No conditional formatting.</b> §7's rule (a) says "incl. CF borders" in so many words and its
/// rule (b) says no such thing, so the CF seam <see cref="SheetBorders"/> reads a border through
/// (<see cref="ICellFacets"/>) is not read here. FS-04's fills are §12's <em>layer 4</em>, painted
/// over the cell fills of layer 3 and over the gridlines of layer 2 either way.
/// </para>
/// </remarks>
internal sealed class SheetFills
{
    private readonly StyleTable _styles;
    private readonly CellStyleLadder _ladder;

    /// <summary>Builds the resolver over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal SheetFills(Sheet sheet, StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        _styles = styles;
        _ladder = new CellStyleLadder(sheet);
    }

    /// <summary>Whether one cell's effective format states a fill that paints something.</summary>
    /// <param name="cell">The cell; may name a cell the sheet states nothing for, or none at all.</param>
    /// <returns>
    /// <see langword="true"/> when the fill FS-01 §6.2 resolves for the cell paints at M1;
    /// <see langword="false"/> for a reference outside FS-01 §4.2's addressable grid, which states
    /// nothing and therefore fills nothing.
    /// </returns>
    internal bool At(CellRef cell)
    {
        if (!cell.IsAddressable)
        {
            return false;
        }

        return PrintRegions.StatesAFill(_styles, _styles.Resolve(_ladder.IndexAt(cell)).FillId);
    }
}
