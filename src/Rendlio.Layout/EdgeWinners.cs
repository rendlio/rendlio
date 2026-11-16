namespace Rendlio.Layout;

/// <summary>
/// FS-03 §9.3's decision for each edge of one page, reported as the walk makes it — the seam §7's
/// suppression rule (a) reads.
/// </summary>
/// <remarks>
/// <para>
/// <b>§7 names this dependency in its own words.</b> "An edge is not drawn as a gridline where (a) a
/// border (any style ≠ none, incl. CF borders) paints that edge" — so the gridline layer does not
/// re-resolve §9.1 over the same two cells, it reads what §9.3 decided. Re-resolving would be a
/// second spelling of the conflict, of §8.9's merge mapping and of the gather that reaches one cell
/// outside the slice, and the two spellings would then have to be kept agreeing by hand.
/// </para>
/// <para>
/// <b>Pushed per edge rather than published as a grid, because a page can be enormous.</b> A grid of
/// booleans would be <c>rows × columns</c> of the slice, and FS-12 §2 T18's shape — a print area
/// over hidden rows and columns — puts 1 048 576 × 16 384 zero-extent entries on one page.
/// <see cref="BorderLayer"/>'s own state is <c>O(rows + columns)</c> for exactly that reason, and a
/// consumer that materialised the cross-product would undo it. What a sink accumulates instead is
/// its own output, which exists only for an edge with extent.
/// </para>
/// <para>
/// <b>The coordinates come with the edge.</b> They are the prefix sums §9.3 already computed at
/// final scale from the same grid and the same §6.5 placement; recomputing them in the sink would
/// be a second spelling of the page's geometry, and two layers whose strokes did not land on the
/// same line is precisely the defect §7's suppression exists to avoid.
/// </para>
/// <para>
/// <b>The <c>painted</c> flag means ink, not a winner.</b> §9.1 ranks a hidden neighbour like any
/// other and the drop is at emission (<see cref="BorderLayer"/>'s remarks), so an edge whose own
/// entry has zero extent has a winner and paints nothing. Rule (a) suppresses where a border
/// "paints that edge", so the flag carries the emission test and not the ranking's outcome.
/// </para>
/// </remarks>
internal interface IEdgeWinners
{
    /// <summary>One edge of §9.3 step 1's horizontal grid.</summary>
    /// <param name="lowerRow">
    /// The row <em>below</em> the edge, 1-based: the edge separates <c>lowerRow − 1</c> from
    /// <c>lowerRow</c>. For the page's top edge that is its first body row, and for the bottom edge
    /// the row after its last — neither of which need be on the page.
    /// </param>
    /// <param name="column">The column the edge spans, 1-based.</param>
    /// <param name="x1">The left end, page space, points.</param>
    /// <param name="x2">The right end.</param>
    /// <param name="y">The edge's y.</param>
    /// <param name="painted">Whether §9.3 painted a stroke on it.</param>
    public void Horizontal(int lowerRow, int column, double x1, double x2, double y, bool painted);

    /// <summary>One edge of §9.3 step 1's vertical grid.</summary>
    /// <param name="row">The row the edge spans, 1-based.</param>
    /// <param name="rightColumn">
    /// The column <em>right</em> of the edge, 1-based: the edge separates <c>rightColumn − 1</c>
    /// from <c>rightColumn</c>.
    /// </param>
    /// <param name="y1">The top end, page space, points.</param>
    /// <param name="y2">The bottom end.</param>
    /// <param name="x">The edge's x.</param>
    /// <param name="painted">Whether §9.3 painted a stroke on it.</param>
    public void Vertical(int row, int rightColumn, double y1, double y2, double x, bool painted);
}

/// <summary>
/// The sink for a border pass nobody is reading the edges of — the sheet whose
/// <c>printOptions/@gridLines</c> is clear, and every caller that wants §9.3's ops alone.
/// </summary>
/// <remarks>
/// The fixed point <see cref="NoCellFacets"/> is for the CF seam, for the same reason and with the
/// same use: it is the honest answer for a caller with nothing to say, and it is the control arm an
/// assertion about §7's suppression is taken against.
/// </remarks>
internal sealed class NoEdgeWinners : IEdgeWinners
{
    /// <summary>The shared instance; the type carries no state.</summary>
    internal static NoEdgeWinners Instance { get; } = new();

    private NoEdgeWinners()
    {
    }

    /// <inheritdoc/>
    public void Horizontal(int lowerRow, int column, double x1, double x2, double y, bool painted)
    {
    }

    /// <inheritdoc/>
    public void Vertical(int row, int rightColumn, double y1, double y2, double x, bool painted)
    {
    }
}
