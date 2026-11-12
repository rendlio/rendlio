using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §6.2 — the manual page breaks of one axis of one print area, as the positions §6.3 step 5
/// closes a strip or band after.
/// </summary>
/// <remarks>
/// <para>
/// <b><c>@id</c> is zero-based and the break falls after 1-based row or column number
/// <c>@id</c>.</b> §6.2 quotes ECMA-376 §18.3.1.3 — "breaks occur above the specified row / left of
/// the specified column" — and draws the conclusion; a <c>brk id="10"</c> therefore ends a page at
/// row 10 and starts the next at row 11. Nothing here re-derives that: the model's
/// <see cref="PageBreak.Id"/> is the attribute verbatim and FS-03 §6.2 owns what it means.
/// </para>
/// <para>
/// <b>Only <c>@man="1"</c> breaks are honoured</b> (§6.2: "non-manual ones are Excel's cached
/// auto-breaks; we recompute our own"), and the schema default of <c>@man</c> is <c>false</c>, so an
/// absent attribute is a cached break too. <c>@min</c>/<c>@max</c> are not read — §6.2: "every break
/// is treated as full-width/full-height".
/// </para>
/// <para>
/// <b>A break at or outside the area's edges is a no-op</b> (§6.2), which here means: a position
/// below the area's first index or at or past its last one is dropped. Not a deviation and not a
/// report entry — the FS states the break has no effect, so nothing is approximated. A break naming a
/// hidden row or column is kept: §6.2 says it "is still honored positionally", and the grid carries
/// hidden entries at zero extent so the position exists.
/// </para>
/// <para>
/// <b>A <c>brk</c> with no <c>@id</c> states no position and is dropped — FS-03 OPEN-24.</b> The
/// attribute is required by the schema, §6.2 states no rule for its absence, and the reading
/// implemented is the one that needs no rule §6.2 does not state: there is nothing to honour. No
/// report entry, on OPEN-17's disposition — the W3xxx table has no code for it, and adding one is an
/// FS change rather than an implementation choice. The row's discovery task is in FS-03's
/// Open-decisions table.
/// </para>
/// <para>
/// <b>Bounded by the file.</b> The walk is one pass over the <c>brk</c> elements the sheet states and
/// the set it builds holds at most one entry per distinct position inside the area — so thousands of
/// breaks cost thousands of steps, and a break restated ten thousand times costs one entry. Nothing
/// here is proportional to the area.
/// </para>
/// </remarks>
internal static class ManualBreaks
{
    /// <summary>
    /// The positions inside <paramref name="extent"/> after which a manual break closes a strip or
    /// band, ascending and without duplicates.
    /// </summary>
    /// <param name="breaks">
    /// <c>rowBreaks/brk</c> or <c>colBreaks/brk</c> in document order (<c>PrintSettings.RowBreaks</c>
    /// / <c>ColumnBreaks</c>).
    /// </param>
    /// <param name="extent">The area's rows or columns, 1-based and inclusive.</param>
    /// <returns>
    /// The honoured positions <c>k</c> with <c>extent.First ≤ k &lt; extent.Last</c>, ascending. A
    /// break after <c>k</c> puts <c>k</c> on one page and <c>k + 1</c> on the next.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="breaks"/> is <see langword="null"/>.</exception>
    internal static SortedSet<int> After(IReadOnlyList<PageBreak> breaks, PageBand extent)
    {
        ArgumentNullException.ThrowIfNull(breaks);

        SortedSet<int> after = [];
        foreach (PageBreak brk in breaks)
        {
            // §6.2: only @man="1". The schema default is false, which `Manual ?? false` is.
            if (brk.Manual != true)
            {
                continue;
            }

            // OPEN-24: no @id, no position, nothing to honour.
            if (brk.Id is not int position)
            {
                continue;
            }

            // §6.2: "Breaks at or outside the print range edges are no-ops". A break after the
            // area's last index is at its edge; one after an index before the area's first is
            // outside it; and one after First − 1 is "above the first row", which is the edge too.
            if (position < extent.First || position >= extent.Last)
            {
                continue;
            }

            after.Add(position);
        }

        return after;
    }
}
