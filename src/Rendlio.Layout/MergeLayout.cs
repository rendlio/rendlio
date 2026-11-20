using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One merged range as one page draws it (FS-03 §8.9): the union rect in that page's block space,
/// where the walk reaches it in §12's row-major order, and the slice clip a range crossing a page
/// boundary owes.
/// </summary>
/// <param name="Merge">The range.</param>
/// <param name="FirstDrawnRow">The first of the range's rows the page draws — where §12's row-major walk reaches it.</param>
/// <param name="FirstDrawnColumn">The first of its columns the page draws — its place inside that row.</param>
/// <param name="XPt">The union's left edge, in the page block's sheet-space points.</param>
/// <param name="YPt">Its top edge.</param>
/// <param name="WidthPt">Its width — the member columns' §2 widths, hidden members at zero.</param>
/// <param name="HeightPt">Its height — the member rows' §3 heights, on the same terms.</param>
/// <param name="PaintLimit">
/// §8.9's "every page draws it clipped to that page's slice", in coordinates local to the union's
/// top-left corner; <see langword="null"/> for a range this page draws whole.
/// </param>
internal sealed record MergePlacement(
    CellRange Merge,
    int FirstDrawnRow,
    int FirstDrawnColumn,
    double XPt,
    double YPt,
    double WidthPt,
    double HeightPt,
    IrRect? PaintLimit)
{
    /// <summary>The union rect, for the §12 layer that paints the anchor's fill across it.</summary>
    /// <remarks>
    /// §8.9: "the anchor's effective fill paints the whole union rect." The emission is layer 3's,
    /// which is its own child's; the geometry is this section's, and it is exposed here so that the
    /// fill and the content cannot end up drawn against two rectangles. It is in the page block's
    /// space, like every other rect this layer produces — <see cref="PagePlacement"/>'s origin and
    /// §5.3's scale are applied once, by the page walk.
    /// </remarks>
    internal IrRect UnionRect => new(XPt, YPt, WidthPt, HeightPt);
}

/// <summary>
/// FS-03 §8.9 — merged-cell layout for one sheet: which ranges each page draws, the union rect it
/// draws them over, the slice clip a range crossing a page boundary takes, and the report entries
/// the section owes once per merge.
/// </summary>
/// <remarks>
/// <para>
/// <b>What §8.9 gives this module, and where each half lives.</b> The layout rect is "the union of
/// the member cell rects (including hidden members' zero sizes)" and is <see cref="MergePlacement"/>'s;
/// "content, alignment, wrap, rotation come from the top-left anchor cell only" is the cell pass
/// laying the anchor out against that rect (<see cref="CellContentLayout"/>), which also makes
/// "wrapping width = union inner width" fall out of §8.1 rather than be a second rule; "values
/// stored in non-anchor members are ignored" is the cell pass's own early return; the fill sentence
/// is <see cref="MergePlacement.UnionRect"/>, exposed for layer 3; the border sentence is
/// <see cref="BorderLayer"/>'s, which landed with §9 and already maps the anchor's four sides onto
/// the union's and leaves the interior edges declaring nothing (FS-03 <b>OPEN-29</b>); the "no
/// gridlines" half of that same sentence is <see cref="GridlinePage"/>'s; and <b>W3013</b> is here.
/// </para>
/// <para>
/// <b>"Laid out once in sheet space; every page draws it clipped to that page's slice."</b> The
/// union rect is positioned from the page's own axes, which carry the offsets of the columns and
/// rows the page draws, and extrapolated outward over the grid for the members it does not — so a
/// range reaching off the left of a strip starts at a negative offset and the drawn part still lands
/// exactly where the strip's own cells do. The clip is the drawn part
/// (<see cref="MergePlacement.PaintLimit"/>): §8.10's wrapper is what carries it onto the page, so a
/// range the page draws whole pays for no clip at all, which is the same economy §8.10 states for
/// every other cell.
/// </para>
/// <para>
/// <b>The anchor may be off the page, and that is the point.</b> A range crossing a strip boundary
/// has its anchor on one page and the rest on the next, and §8.9 says <em>every</em> page draws it —
/// so the second page draws content whose anchor cell it never walks. That is why the ranges are
/// walked from here rather than reached through the cell walk: <see cref="Page"/> answers with every
/// range the page touches, and <see cref="PageContent"/> interleaves them into §12's row-major order
/// at the first row and column of each that the page draws.
/// </para>
/// <para>
/// <b>A range that reaches §6.1's repeated title band — FS-03 <b>OPEN-43</b>.</b> A page that
/// repeats titles draws one sheet row twice and puts two non-adjacent sheet rows next to each other
/// in page space, and §8.9's "once in sheet space" states nothing for a range that spans the seam.
/// Implemented: the rect runs from the first member the page draws to the last, with the members
/// outside that run extrapolated over the grid — which is the sheet-space union for every range that
/// does not span the seam, and for one that does is the rectangle covering exactly the members this
/// page holds. The row's discovery task is in FS-03's Open-decisions table.
/// </para>
/// <para>
/// <b>W3013 is decided from the pagination and not from the pages.</b> "Once per merge" is a
/// cardinality this class has to guarantee, so the question asked is whether §6.3 cut a strip or
/// band boundary through the range — which is a fact about the area's axes, known before any page is
/// walked and independent of how many pages then draw it. The area's own edges are not boundaries:
/// §4.1 paginates each print area separately and §8.9's row says "crosses a strip/band boundary", so
/// a range half outside the printed rectangle is clipped by §4 and raises nothing.
/// </para>
/// <para>
/// <b><c>F-LAY-merge</c> is decided from the pages</b>, because it says the section was applied to a
/// range that was drawn — and a range inside a title band §4.1's area excludes is drawn on every
/// page that repeats it while intersecting no area at all. One occurrence per range, whatever the
/// page count, at the range's own A1 reference.
/// </para>
/// <para>
/// <b>Cost.</b> One pass over the sheet's merges per page, each projecting two axis ranges; the
/// projection is constant except for the members outside the drawn run, which it sums over the
/// grid and which are bounded by the grid FS-12 §5's <c>RENDLIO_MAX_GRID_ENTRIES</c> caps. The
/// merge count itself is capped by <c>RENDLIO_MAX_MERGED_RANGES</c>.
/// </para>
/// <para>Pure over the sheet and its pagination: no clock, no culture, no randomness.</para>
/// </remarks>
internal sealed class MergeLayout
{
    private readonly Sheet _sheet;
    private readonly CellRange[] _merges;
    private readonly bool[] _crossesBreak;
    private readonly bool[] _drawn;

    /// <summary>Builds the layer over one sheet and the pagination §6 produced for it.</summary>
    /// <param name="sheet">The sheet, for its <c>mergeCells</c> and its name.</param>
    /// <param name="areas">§6.3's strips and bands per print area — where W3013's question is answered.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal MergeLayout(Sheet sheet, IReadOnlyList<AreaPages> areas)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(areas);

        _sheet = sheet;
        _merges = [.. sheet.Merges];
        _crossesBreak = new bool[_merges.Length];
        _drawn = new bool[_merges.Length];
        Index = new MergeIndex(sheet.Merges);

        for (int at = 0; at < _merges.Length; at++)
        {
            foreach (AreaPages area in areas)
            {
                if (CrossesABoundary(_merges[at], area))
                {
                    _crossesBreak[at] = true;
                    break;
                }
            }
        }
    }

    /// <summary>The membership lookup the cell pass and §7's layer share — one index per sheet.</summary>
    internal MergeIndex Index { get; }

    /// <summary>Every range this page draws part of, in §12's row-major order.</summary>
    /// <param name="columns">The page's column axis.</param>
    /// <param name="rows">Its row axis.</param>
    /// <returns>The placements, ordered by the first row and column of each that the page draws; empty for a sheet with no merges.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal IReadOnlyList<MergePlacement> Page(PageAxis columns, PageAxis rows)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);

        if (_merges.Length == 0)
        {
            return [];
        }

        List<MergePlacement> placements = [];
        for (int at = 0; at < _merges.Length; at++)
        {
            CellRange merge = _merges[at];
            if (!columns.TryProject(merge.From.Col1, merge.To.Col1, out PageSpan across)
                || !rows.TryProject(merge.From.Row1, merge.To.Row1, out PageSpan down))
            {
                continue;
            }

            _drawn[at] = true;
            placements.Add(new MergePlacement(
                merge,
                FirstDrawnRow: down.FirstDrawn,
                FirstDrawnColumn: across.FirstDrawn,
                across.OffsetPt,
                down.OffsetPt,
                across.ExtentPt,
                down.ExtentPt,
                SliceClip(across, down)));
        }

        // FS-01 §4.7 has already rejected overlapping ranges (W1008), so no two placements share a
        // top-left drawn member; the range's own corner is a tie-break the ordering does not need
        // and carries so that the order is total whatever a future overlap rule admits.
        placements.Sort(static (left, right) =>
        {
            int order = left.FirstDrawnRow.CompareTo(right.FirstDrawnRow);
            if (order != 0)
            {
                return order;
            }

            order = left.FirstDrawnColumn.CompareTo(right.FirstDrawnColumn);
            if (order != 0)
            {
                return order;
            }

            order = left.Merge.From.Row1.CompareTo(right.Merge.From.Row1);
            return order != 0 ? order : left.Merge.From.Col1.CompareTo(right.Merge.From.Col1);
        });

        return placements;
    }

    /// <summary>The sheet's §8.9 records, written after its last page.</summary>
    /// <param name="report">The report accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// One <c>F-LAY-merge</c> <see cref="FeatureStatus.Rendered"/> per range a page drew, and one
    /// <b>W3013</b> per range §6.3 cut a boundary through — the cadence FS-03's own table states
    /// ("once per merge"). The two are decided from different places for the reason the class
    /// remarks give, and both are written here so that neither can be written twice.
    /// </remarks>
    internal void Report(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        for (int at = 0; at < _merges.Length; at++)
        {
            if (!_drawn[at])
            {
                continue;
            }

            string reference = Reference(_merges[at]);
            report.Add(Features.F_LAY_Merge, FeatureStatus.Rendered, ReportLocation.ForCell(_sheet.Name, reference));

            if (_crossesBreak[at])
            {
                report.Warn(
                    LayoutWarnings.MergeCrossesPageBreak,
                    LayoutWarnings.Severity(LayoutWarnings.MergeCrossesPageBreak),
                    [reference],
                    ReportLocation.ForCell(_sheet.Name, reference));
            }
        }
    }

    /// <summary>A range as W3013's <c>{ref}</c> spells it — <c>C5:D6</c>.</summary>
    internal static string Reference(CellRange merge) => $"{merge.From.ToA1()}:{merge.To.ToA1()}";

    /// <summary>§8.9's "clipped to that page's slice", or <see langword="null"/> for a range drawn whole.</summary>
    private static IrRect? SliceClip(PageSpan across, PageSpan down)
    {
        if (across.Whole && down.Whole)
        {
            return null;
        }

        return new IrRect(
            across.DrawnStartPt - across.OffsetPt,
            down.DrawnStartPt - down.OffsetPt,
            across.DrawnEndPt - across.DrawnStartPt,
            down.DrawnEndPt - down.DrawnStartPt);
    }

    /// <summary>Whether §6.3 cut a strip or band boundary through a range, inside one print area.</summary>
    /// <remarks>
    /// The range is clipped to the area first: a range half outside the printed rectangle is cut by
    /// §4 and not by a page break, and §8.9's row is worded over the boundary and not over the edge.
    /// A range the area does not reach at all spans no band of it and answers <see langword="false"/>.
    /// </remarks>
    private static bool CrossesABoundary(CellRange merge, AreaPages area) =>
        Bands(merge.From.Row1, merge.To.Row1, area.Area.From.Row1, area.Area.To.Row1, area.RowBands) > 1
        || Bands(merge.From.Col1, merge.To.Col1, area.Area.From.Col1, area.Area.To.Col1, area.ColStrips) > 1;

    /// <summary>How many of an axis's bands a range reaches, once clipped to the area.</summary>
    private static int Bands(int first, int last, int areaFirst, int areaLast, IReadOnlyList<PageBand> bands)
    {
        int from = Math.Max(first, areaFirst);
        int to = Math.Min(last, areaLast);
        if (from > to)
        {
            return 0;
        }

        int reached = 0;
        foreach (PageBand band in bands)
        {
            if (band.First <= to && band.Last >= from)
            {
                reached++;
            }
        }

        return reached;
    }
}
