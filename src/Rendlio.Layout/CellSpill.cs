using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Layout;

/// <summary>FS-03 §8.8 step 1's direction table, resolved: which way a cell's text may run.</summary>
/// <remarks>
/// Two independent flags rather than three named directions, because §8.8's <c>center</c> row is
/// "both" and step 2's walk is then the same walk run twice — each side stopping at its own first
/// non-admitting cell, which is what makes the two flags carry the whole table.
/// </remarks>
/// <param name="Left">Whether the text may run into the columns left of the cell (§8.8 step 1's <c>right</c> row).</param>
/// <param name="Right">Whether it may run into the columns right of it (the <c>left</c> row).</param>
internal readonly record struct SpillSides(bool Left, bool Right)
{
    /// <summary>Neither side — §8.8 step 1's <c>fill</c> and <c>centerContinuous</c> rows.</summary>
    internal static SpillSides None { get; }

    /// <summary>Whether §8.8 step 2's walk runs at all.</summary>
    internal bool Any => Left || Right;
}

/// <summary>
/// What FS-03 §8.8 step 2's walk admitted on each side of a spilling cell: the width the admitted
/// neighbours add to §8.8 step 3's allowed rect, and how many of them there were.
/// </summary>
/// <remarks>
/// The count is not the width divided by anything — a skipped zero-width column adds neither — and
/// it is carried because it is the one thing that separates "nothing admitted" from "admitted a
/// column of no width", which cannot happen: a zero-width column is skipped rather than admitted, so
/// an admitted column always adds a positive width and <see cref="Any"/> could be read off either.
/// It is read off the count because that is the question §8.8 asks.
/// </remarks>
/// <param name="LeftPt">The admitted width to the left, in sheet-space points.</param>
/// <param name="RightPt">The admitted width to the right.</param>
/// <param name="LeftColumns">How many columns were admitted to the left.</param>
/// <param name="RightColumns">How many to the right.</param>
/// <param name="LeftAtTrimEdge">
/// Whether the leftward walk ran out of columns at the left edge of a print range FS-03 §4.2
/// <em>trimmed</em> — rather than at a neighbour that refused, at a strip boundary inside the range,
/// or at the grid's own first column. <b>OPEN-46</b>: §4.2 states no rule for whether an overflowing
/// cell makes the cells its overflow reaches significant, so the columns past that edge may be ones
/// Excel prints — and <c>&gt; 1</c> is the clause that says there ARE columns past it. A range
/// starting at <c>A</c> was not trimmed on this side: the overflow reaches no cell, so the row's
/// question has no subject and none of its answers can move the clip.
/// </param>
/// <param name="RightAtTrimEdge">
/// The same question on the right, bounded by <see cref="CellRef.MaxColumn"/> the same way — a range
/// ending at <c>XFD</c> has nothing past it either.
/// </param>
internal readonly record struct SpillExtent(
    double LeftPt,
    double RightPt,
    int LeftColumns,
    int RightColumns,
    bool LeftAtTrimEdge = false,
    bool RightAtTrimEdge = false)
{
    /// <summary>No neighbour admitted spill — the extent of every cell §8.8 does not reach.</summary>
    internal static SpillExtent None { get; }

    /// <summary>Whether any neighbour admitted the text.</summary>
    internal bool Any => LeftColumns > 0 || RightColumns > 0;
}

/// <summary>
/// FS-03 §8.8 — overflow into neighbours. The section's preconditions, its direction table, and the
/// cell-by-cell admission walk that decides how far §8.8 step 3's allowed paint rect reaches.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this decides and what it does not.</b> §8.8 widens the <em>allowed rect</em> and moves no
/// text: §8.2 has already placed each line against the cell's own inner box, and step 3 says the
/// rect is "the union of the own inner box and the admitted neighbours' full widths" without saying
/// anything about where the pen goes. So a centred cell whose two sides admit different widths still
/// draws its text centred in its own box — step 1's "half the overhang each side" is what centring
/// already does — and the side that ran out of admitting neighbours is the side §8.10 clips. That is
/// the only reading under which steps 1 and 3 describe one behaviour rather than two.
/// </para>
/// <para>
/// <b>The walk, clause by clause (step 2).</b> "A neighbour admits spill iff it has no cached
/// value/inline string (style-only cells admit spill) and is not part of a merged range and is not
/// hidden (width 0 blocks nothing — skip over it, it contributes 0 width). Extend cell by cell until
/// the first non-admitting cell or the edge of the page strip." Each clause is one test in
/// <see cref="Admits"/> and <see cref="Walk"/>, and the walk stops at the first that fails.
/// </para>
/// <para>
/// <b>"No cached value" is §4.2(a)'s reading of a value</b>, through <see cref="PrintRegions.HasContent"/> —
/// the same predicate §8.2's <c>centerContinuous</c> run uses for its own "have no value" clause
/// (<see cref="CenterContinuousRuns"/>), so a cell the one section passes through is a cell the other
/// does too. A cell absent from <c>sheetData</c> has no value, which is §8.8's "style-only cells
/// admit spill" from the other side: a cell with a fill and no value admits, and so does one the
/// sheet never states.
/// </para>
/// <para>
/// <b>Zero width neither admits nor blocks, and the two halves of that are one sentence.</b> §8.8
/// lists "is not hidden" among the admission conditions and then says a width-0 column "blocks
/// nothing — skip over it, it contributes 0 width". So a hidden neighbour is not admitted (it
/// contributes no width — it has none) and is not the "first non-admitting cell" either: the walk
/// passes over it and carries on. Read as written, that is true of a hidden column whatever it
/// holds, because a column of no width is what "blocks nothing" is said of; a hidden column holding
/// a value therefore does not stop the extension, and <b>OPEN-42</b> owns the reading.
/// </para>
/// <para>
/// <b>Hidden rows never spill and never receive spill (§3.3), and it costs nothing here.</b> Spill
/// runs along a row, so a hidden row can only receive spill from a cell of its own row, and its
/// cells are never laid out at all — <see cref="PageContent"/> skips a row of zero height before any
/// text is shaped for it. Neither half is a test in this file, and both are asserted.
/// </para>
/// <para>
/// <b>The edge the walk ran out of columns at is not always one the file drew — OPEN-46.</b> Step 2
/// ends the extension "at the first non-admitting cell or the edge of the page strip", and step 3's
/// closing sentence ("a cell whose every neighbour refused … records nothing") is written for the
/// first of those: a neighbour that holds a value is one Excel stops at as well, so the clip is
/// faithful and there is nothing to record. The second splits in two. A strip boundary <em>inside</em>
/// the print range is a page break Excel prints against too — still faithful, still silent. But when
/// the range is FS-03 §4.2's <em>trimmed</em> used range, its outer edge is a rectangle this engine
/// derived from which cells are "significant", and §4.2 lists no clause that makes a cell
/// significant because someone else's text would reach it. Whether Excel widens the automatic print
/// range for overflow text is unstated in both directions, so a walk that ended there is recorded
/// (<see cref="SpillExtent.LeftAtTrimEdge"/>, <see cref="SpillExtent.RightAtTrimEdge"/>) and
/// <see cref="CellContentLayout.SpillTrimEdgeApproximatedDetail"/> names the row. An explicit §4.1
/// print area is not this: the rectangle came from the file, and step 3's "clipped to the page body"
/// already decides it.
/// </para>
/// <para>
/// <b>Nor is the grid's own bound, and that one is not a judgement call.</b> OPEN-46 asks about
/// "the cells its overflow reaches", so it needs a cell out there to ask about. A leftward overflow
/// in column <c>A</c> has none — <c>A</c> is the first column the format has, §4.2 trimmed nothing
/// away on that side, and every one of the row's candidate answers leaves this clip exactly where it
/// is. The same holds rightwards at <c>XFD</c>. So the two flags require a column to exist past the
/// edge (<c>trim.First &gt; 1</c>, <c>trim.Last &lt; </c><see cref="CellRef.MaxColumn"/>): an edge
/// the <em>format</em> draws is as faithful as one the workbook drew, and reporting a widening
/// uncertainty where nothing could widen would put an ordinary right-aligned label beside a data
/// block at exit 1.
/// </para>
/// <para>
/// <b>Two spilling cells cannot collide.</b> §8.8 step 5 states it and the reason: "a spilling cell
/// has a value, so it never admits spill". Nothing enforces it — it falls out of
/// <see cref="Admits"/>'s first clause — which is why it is pinned by a test rather than by an
/// expression.
/// </para>
/// <para>Pure over the sheet, the row and the grid: no clock, no culture, no randomness.</para>
/// </remarks>
internal static class CellSpill
{
    /// <summary>
    /// §8.8's preconditions, less the width test the caller makes once the text is measured.
    /// </summary>
    /// <param name="alignment">The cell's effective alignment.</param>
    /// <param name="valueClass">FS-02's classification of the display (§8.8's "FS-02-classified text").</param>
    /// <param name="merged">Whether the cell is part of a merged range (§8.9).</param>
    /// <param name="hasValue">Whether the cell's own value is non-empty (<see cref="PrintRegions.HasContent"/>).</param>
    /// <returns>Whether §8.8 reaches the cell at all.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alignment"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// §8.8 verbatim: "Applies only to: FS-02-classified <b>text</b> (never numbers/dates — §8.1
    /// hash rule), <c>wrapText=0</c>, no shrink, rotation = 0, not merged, cell's own value
    /// non-empty, text wider than <c>wIn</c>." Six of the seven are here; the seventh needs the
    /// shaped width and is asked by <see cref="CellContentLayout"/> once the lines are measured.
    /// </para>
    /// <para>
    /// <b>The wrap clause is asked as <see cref="CellContentLayout.WrapApplies"/> and not as the
    /// stated flag.</b> §8.8 says <c>wrapText=0</c>; §8.5 step 4 says "wrapped cells never spill";
    /// and §8.2's <c>justify</c> row says such a cell "wraps (implies wrap even if wrapText=0)". A
    /// justify cell therefore satisfies §8.8's literal clause and is a wrapped cell §8.5 step 4
    /// excludes by name, so the two sections disagree for exactly the cells §8.2 makes wrap without
    /// the flag. <c>WrapApplies</c> is their union, and under §8.8's own rotation clause it implies
    /// the literal reading — so asking it adds nothing to §8.8 and drops nothing of §8.5.
    /// </para>
    /// <para>
    /// <b>"No shrink" is the stated flag</b> and not §8.7's precondition set: §8.7 applies to a cell
    /// that states <c>shrinkToFit</c> with no wrap and no rotation, and §8.8 requires no wrap and no
    /// rotation anyway, so the two coincide for every cell that reaches this test. The stated flag
    /// is the one §8.8 words, and it is the one that stays right if §8.7's preconditions move.
    /// </para>
    /// <para>
    /// <b>The rotation clause reads <c>@textRotation</c> and not what is drawn</b>, for
    /// <see cref="CellContentLayout.ShrinkApplies"/>'s reason: §8.6 step 5 draws an angled cell
    /// turned, and a face carrying no outlines sends that same cell back to an upright drawing — so a
    /// clause reading what is drawn would spill a rotated cell or not depending on which font the
    /// host resolved. It would also contradict §8.6 step 4's own "no spill, no overhang". The
    /// stacked 255 is out too, which is §8.8's "rotation = 0" read as it is written.
    /// </para>
    /// </remarks>
    internal static bool Applies(CellAlignment alignment, ValueClass valueClass, bool merged, bool hasValue)
    {
        ArgumentNullException.ThrowIfNull(alignment);

        return valueClass == ValueClass.Text
            && !CellContentLayout.WrapApplies(alignment)
            && !alignment.ShrinkToFit
            && alignment.TextRotation == 0
            && !merged
            && hasValue;
    }

    /// <summary>§8.8 step 1's direction table: which sides a resolved §8.2 rule spills into.</summary>
    /// <param name="rule">§8.2's row, as <see cref="CellContentLayout.HorizontalRule.Of"/> resolved it.</param>
    /// <returns>The sides; <see cref="SpillSides.None"/> for <c>fill</c> and <c>centerContinuous</c>.</returns>
    /// <remarks>
    /// §8.8 step 1 verbatim: "left-aligned → right; right-aligned → left; center → both, half the
    /// overhang each side; <c>fill</c>/<c>centerContinuous</c> → never." The rows are read off the
    /// resolved rule rather than off <c>alignment/@horizontal</c>, which is what carries §8.2's
    /// <c>general</c> row into the table — and §8.8's own first precondition makes that row's answer
    /// <c>left</c> every time it is reached, since <c>general</c> over text is left-aligned and
    /// §8.8 admits no other class. <c>justify</c> and <c>distributed</c> resolve to an edge here and
    /// never reach this method: <see cref="Applies"/>'s wrap clause has already excluded them.
    /// </remarks>
    internal static SpillSides SidesOf(CellContentLayout.HorizontalRule rule) => rule.Kind switch
    {
        CellContentLayout.HorizontalKind.Edge => rule.Edge switch
        {
            ContentEdge.Left => new SpillSides(Left: false, Right: true),
            ContentEdge.Right => new SpillSides(Left: true, Right: false),
            ContentEdge.Center => new SpillSides(Left: true, Right: true),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "FS-03 §8.2 has three edge rules."),
        },

        // "fill/centerContinuous → never". Both draw against a box of their own — the copies of the
        // one and the run's union of the other — and §8.8 gives neither a direction.
        CellContentLayout.HorizontalKind.Fill or CellContentLayout.HorizontalKind.CenterContinuous => SpillSides.None,
        _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "FS-03 §8.2 has three shapes of horizontal rule."),
    };

    /// <summary>§8.8 step 2's walk: how far the text is allowed to run, on each admitted side.</summary>
    /// <param name="site">The spilling cell and what the clauses read — its row, the area's grid, the sheet's merges, and the page segment's edges.</param>
    /// <param name="sides">§8.8 step 1's directions for the cell.</param>
    /// <returns>The admitted widths and counts; <see cref="SpillExtent.None"/> when nothing admits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="site"/> is <see langword="null"/>.</exception>
    internal static SpillExtent Extend(CellSite site, SpillSides sides)
    {
        ArgumentNullException.ThrowIfNull(site);

        if (!sides.Any)
        {
            return SpillExtent.None;
        }

        int own = site.Cell.Ref.Col1;
        (double leftPt, int leftColumns, bool leftAtSegmentEdge) = sides.Left
            ? Walk(site, own - 1, site.FirstColumn, step: -1)
            : (0.0, 0, false);
        (double rightPt, int rightColumns, bool rightAtSegmentEdge) = sides.Right
            ? Walk(site, own + 1, site.LastColumn, step: 1)
            : (0.0, 0, false);

        return new SpillExtent(
            leftPt,
            rightPt,
            leftColumns,
            rightColumns,
            leftAtSegmentEdge
                && site.TrimmedColumns is PageBand trimLeft
                && site.FirstColumn == trimLeft.First
                && trimLeft.First > 1,
            rightAtSegmentEdge
                && site.TrimmedColumns is PageBand trimRight
                && site.LastColumn == trimRight.Last
                && trimRight.Last < CellRef.MaxColumn);
    }

    /// <summary>One side's walk, from the first neighbour to the page segment's edge.</summary>
    /// <param name="site">The spilling cell.</param>
    /// <param name="from">The first neighbour — the column beside the cell, on this side.</param>
    /// <param name="stop">The last column the page segment carries on this side; the walk never passes it.</param>
    /// <param name="step"><c>+1</c> rightwards, <c>-1</c> leftwards.</param>
    /// <returns>
    /// The admitted width and column count, and which of step 2's two endings the walk reached:
    /// <c>AtSegmentEdge</c> is <see langword="true"/> when it ran out of columns at
    /// <paramref name="stop"/> and <see langword="false"/> when a neighbour refused it.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The bound is the page segment's edge and not the sheet's: §8.8 step 2 stops at "the edge of
    /// the page strip" and step 3 says "text never crosses a page/strip boundary", so a run that
    /// would have continued onto the next strip is cut here and the allowed rect never has to be
    /// intersected with the page afterwards. <see cref="CellSite.FirstColumn"/> and
    /// <see cref="CellSite.LastColumn"/> are the edges of the segment the cell sits in — the
    /// repeated title band or the body strip — which is what the page actually draws.
    /// </para>
    /// <para>
    /// <b>Which ending it was is the caller's question and not this one's.</b> Step 2 names two, and
    /// they are the same cut of the text here but different facts about the file: a neighbour that
    /// refused is a neighbour Excel stops at too, while running out of columns is only as faithful
    /// as the bound — a strip boundary inside the print range is one Excel draws too, and a print
    /// range §4.2 <em>trimmed</em> is a rectangle this engine derived, which <b>OPEN-46</b> asks
    /// about. <see cref="Extend"/> holds the bound against <see cref="CellSite.TrimmedColumns"/> to
    /// tell those two apart; a walk that never entered its loop — a cell already sitting on
    /// <paramref name="stop"/> — ran out of columns at the first one, which is the same ending.
    /// </para>
    /// </remarks>
    private static (double WidthPt, int Columns, bool AtSegmentEdge) Walk(CellSite site, int from, int stop, int step)
    {
        double widthPt = 0.0;
        int columns = 0;

        for (int column = from; step > 0 ? column <= stop : column >= stop; column += step)
        {
            double columnWidth = CellContentLayout.ColumnWidth(site.Grid, column);

            // "width 0 blocks nothing — skip over it, it contributes 0 width": a hidden column is
            // neither admitted nor the first non-admitting cell, so the walk passes over it.
            if (columnWidth <= 0.0)
            {
                continue;
            }

            if (!Admits(site, column))
            {
                return (widthPt, columns, AtSegmentEdge: false);
            }

            widthPt += columnWidth;
            columns++;
        }

        return (widthPt, columns, AtSegmentEdge: true);
    }

    /// <summary>§8.8 step 2's two admission clauses for one neighbour of non-zero width.</summary>
    /// <param name="site">The spilling cell, for its row and the sheet's merges.</param>
    /// <param name="column">The neighbour's 1-based column.</param>
    /// <returns>Whether the neighbour admits the text.</returns>
    private static bool Admits(CellSite site, int column)
    {
        // "is not part of a merged range": a member of any range ends the extension before it —
        // including a member that holds no value, since it is the range and not the value that stops it.
        if (site.Merges.Covering(site.Row.Index1, column) is not null)
        {
            return false;
        }

        // "has no cached value/inline string (style-only cells admit spill)": a cell the row does
        // not state has none, and one that is present with a fill and no characters has none either.
        Cell? neighbour = CenterContinuousRuns.CellAt(site.Row, column);
        return neighbour is null || !PrintRegions.HasContent(neighbour.Value);
    }
}
