using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §4's domain, for every rule of one sheet: the used range they are all clipped to, derived
/// once, and what one rule's range union comes to inside it.
/// </summary>
/// <remarks>
/// <para><b>One sheet, one used range.</b> §4 intersects a rule's ranges with "the sheet's used
/// range", which is a function of the sheet alone — the same rectangle for all 65 536 rules §8
/// admits. It is derived here at most once, and only when some rule asks, so a sheet whose rules
/// need no statistic touches nothing and a sheet of a thousand rules that do pays for the extent
/// once rather than a thousand times.</para>
/// <para><b>The used range is FS-01 §3's, not FS-03 §4.2's.</b> §3 of the parse module makes
/// <c>dimension</c> ignored and the used range "computed from actual cells", so it is the extent the
/// sheet's cells span and nothing else: a <c>@sqref</c> naming a whole column has a domain the size
/// of that column's slice of the extent rather than 1 048 576 cells. FS-03 §4.2's *trimmed* range is
/// a different set — its clause (d) counts a cell as significant when an evaluated CF rule formats
/// it, so a statistics domain defined against it would be defined in terms of its own output. §4
/// cites neither by name; FS-01 §3's is the one that is a function of the input alone. It is derived
/// by <see cref="SheetExtent"/>, which FS-03 §4.1 clips a whole-column print area to for the same
/// reason (<b>OPEN-48</b>) — one rectangle, one derivation, so the two clips cannot drift.</para>
/// <para>The rows' own order is not relied on by that derivation — every corner is a min or a max —
/// though the bounded walk in <see cref="CfRangeStatistics.Compute"/> does rely on it, as §3's
/// per-cell lookup already does.</para>
/// <para><b>One list of ranges is read once.</b> The rules of one block share the block's list, and a file
/// can state ten thousand ranges once and 65 536 rules over them. So what a list comes to — its size, its
/// statistics, its duplicates — is kept by the list and not by the rule (<see cref="CfUnion"/>).</para>
/// <para><b>A domain size costs no cached value.</b> §8 caps "cells in one rule's statistics
/// domain", and <see cref="CellsFor"/> answers that from the rule's ranges and the used range alone.
/// The cap is therefore measurable <em>before</em> the walk it exists to prevent — which it would
/// not be if the only route to the number ran through
/// <see cref="CfRangeStatistics.DomainCells"/>, computed by that very walk.</para>
/// </remarks>
internal sealed class CfDomain
{
    private readonly Sheet _sheet;
    private readonly Lazy<CellRange?> _usedRange;
    private readonly Dictionary<IReadOnlyList<CellRange>, CfUnion> _unions = new(ReferenceEqualityComparer.Instance);

    /// <summary>Binds the domain to one sheet. Nothing is derived until something asks.</summary>
    /// <param name="sheet">The sheet, from the FS-01 §4.1 model.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is null.</exception>
    internal CfDomain(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        _sheet = sheet;
        _usedRange = new Lazy<CellRange?>(() => SheetExtent.Of(sheet));
        Reading = CfReading.Unmetered;
        Keys = new CfValueKeys(Reading);
    }

    /// <summary>The caps every walk over this domain is charged to; none until <see cref="ChargeTo"/>.</summary>
    internal CfCaps? Caps { get; private set; }

    /// <summary>What the sheet's rules read texts through.</summary>
    internal CfReading Reading { get; private set; }

    /// <summary>§5.4's keys of the sheet's values.</summary>
    internal CfValueKeys Keys { get; private set; }

    /// <summary>Has every walk and every text charged to the sheet's caps. Before anything is read.</summary>
    /// <param name="caps">The caps, which ask this domain how large a rule's is.</param>
    internal void ChargeTo(CfCaps caps)
    {
        ArgumentNullException.ThrowIfNull(caps);
        Caps = caps;
        Reading = new CfReading(caps);
        Keys = new CfValueKeys(Reading);
    }

    /// <summary>What a list of ranges comes to on this sheet.</summary>
    /// <param name="ranges">A rule's range union, the very list its block states.</param>
    /// <returns>The same answer for the same list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is null.</exception>
    internal CfUnion For(IReadOnlyList<CellRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);

        lock (_unions)
        {
            if (!_unions.TryGetValue(ranges, out CfUnion? union))
            {
                _unions[ranges] = union = new CfUnion(_sheet, ranges, this);
            }

            return union;
        }
    }

    /// <summary>
    /// FS-01 §3's used range for the sheet — the extent its cells span — or <see langword="null"/>
    /// when it holds no cell at all and there is no extent to speak of.
    /// </summary>
    internal CellRange? UsedRange => _usedRange.Value;

    /// <summary>
    /// How many cells one rule's domain holds: the union of its ranges intersected with
    /// <see cref="UsedRange"/>, counted once each however many of them cover a cell.
    /// </summary>
    /// <param name="ranges">The rule's range union, in document order (FS-04 §2).</param>
    /// <returns>The count. Zero when the sheet holds no cell, or when nothing overlaps.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is null.</exception>
    /// <remarks>
    /// The quantity FS-04 §8 caps ("max 4 000 000 cells in one rule's statistics domain"), and it
    /// reads no cached value: the caps child meters a rule from this, then decides whether the rule
    /// is walked at all. Overlapping <c>@sqref</c> tokens are a union rather than a sum — §4 says
    /// "the union of that rule's ranges" — so a rule stating one range twice does not read as twice
    /// the domain. It counts <em>cells</em>, not values, which is the other half of the pair §8's
    /// cap and §5.5's <c>n</c> respectively need.
    /// </remarks>
    internal long CellsFor(IReadOnlyList<CellRange> ranges) => For(ranges).Cells;

    /// <summary>Computes one rule's statistics over this sheet (FS-04 §4).</summary>
    /// <param name="ranges">The rule's range union, in document order (FS-04 §2).</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is null.</exception>
    internal CfRangeStatistics StatisticsFor(IReadOnlyList<CellRange> ranges) => For(ranges).Statistics;
}

/// <summary>
/// One list of ranges over one sheet, and what the rules that state it ask of it: each worked out at the
/// first rule that asks.
/// </summary>
internal sealed class CfUnion
{
    private readonly Lazy<long> _cells;
    private readonly Lazy<bool> _wholeBands;
    private readonly Lazy<CfRangeStatistics> _statistics;

    /// <summary>Binds a list to a sheet. Nothing is read until something asks.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="ranges">The ranges.</param>
    /// <param name="domain">The sheet's domain, for its used range and what a walk is charged to.</param>
    internal CfUnion(Sheet sheet, IReadOnlyList<CellRange> ranges, CfDomain domain)
    {
        _cells = new Lazy<long>(() => domain.UsedRange is CellRange used ? CfRangeSweep.Cells(ranges, used) : 0);
        _wholeBands = new Lazy<bool>(() => CfRanges.CoversWholeRowsOrColumns(ranges));
        _statistics = new Lazy<CfRangeStatistics>(() => CfRangeStatistics.Compute(sheet, ranges, Cells, domain.Caps));
        Duplicates = new CfDuplicateKeys(sheet, ranges, domain.Keys, domain.Caps);
    }

    /// <summary>§4's domain size: the union's cells inside the used range, each once.</summary>
    internal long Cells => _cells.Value;

    /// <summary>Whether a range of it covers whole rows or whole columns, which is W2509's question.</summary>
    internal bool CoversWholeBands => _wholeBands.Value;

    /// <summary>§4's statistics of its numbers.</summary>
    internal CfRangeStatistics Statistics => _statistics.Value;

    /// <summary>§5.4's index of its values, which reads nothing before it is asked.</summary>
    internal CfDuplicateKeys Duplicates { get; }
}
