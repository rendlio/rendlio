using Rendlio.Model;
using Rendlio.NumberFormats;
using ModelValue = Rendlio.Model.CellValue;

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
/// <param name="RightAtTrimEdge">
/// Whether the rightward walk ran out of columns at the right edge of a print range FS-03 §4.2
/// <em>trimmed</em> — rather than at a neighbour that refused, at the end of the text,
/// or at the grid's own last column. The range reaches to the last column the text touches as Excel
/// counts it (§4.2), so this is a text drawn wider than that — and
/// <c>&lt; </c><see cref="CellRef.MaxColumn"/> is the clause that says there ARE
/// columns past it. There is no such flag on the left: §4.2's range begins at column <c>A</c>.
/// </param>
internal readonly record struct SpillExtent(
    double LeftPt,
    double RightPt,
    int LeftColumns,
    int RightColumns,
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
/// the first non-admitting cell or the text's own end." Each clause is one test in
/// <see cref="Admits"/> and <see cref="Walk"/>, and the walk stops at the first that fails.
/// </para>
/// <para>
/// <b>"No value" is §4.2(a)'s reading of a value</b>, the one §8.2's <c>centerContinuous</c> run uses too
/// (<see cref="CenterContinuousRuns"/>): an empty text is one. A cell absent from <c>sheetData</c> has none, and so
/// has one with nothing but a format, so both admit the text.
/// </para>
/// <para>
/// <b>Zero width neither admits nor blocks, and the two halves of that are one sentence.</b> §8.8
/// lists "is not hidden" among the admission conditions and then says a width-0 column "blocks
/// nothing — skip over it, it contributes 0 width". So a hidden neighbour is not admitted (it
/// contributes no width — it has none) and is not the "first non-admitting cell" either: the walk
/// passes over it and carries on. Read as written, that is true of a hidden column whatever it
/// holds, because a column of no width is what "blocks nothing" is said of; a hidden column holding
/// a value therefore does not stop the extension, as in Excel (measured).
/// </para>
/// <para>
/// <b>Hidden rows never spill and never receive spill (§3.3), and it costs nothing here.</b> Spill
/// runs along a row, so a hidden row can only receive spill from a cell of its own row, and its
/// cells are never laid out at all — <see cref="PageContent"/> skips a row of zero height before any
/// text is shaped for it. Neither half is a test in this file, and both are asserted.
/// </para>
/// <para>
/// <b>The edge of a page stops no text.</b> Excel prints every page as a window on the sheet: the text is cut where
/// the page ends and goes on where the next one begins, to both sides and beside repeated title columns too, and a text
/// that begins outside the print area runs into it (measured). So the walk goes past the page, and
/// <see cref="CellSite.PaintLimit"/> cuts what the page does not show.
/// </para>
/// <para>
/// <b>The end of the <em>automatic</em> range is another thing.</b> It reaches to the last column the text touches in the
/// width Excel gives it (§4.2 (f)), so a text that is left over there is one drawn wider, and it is recorded
/// (<see cref="SpillExtent.RightAtTrimEdge"/>). An explicit §4.1 print area is not this: Excel cuts there as well.
/// </para>
/// <para>
/// <b>Nor is the grid's own bound.</b> A leftward overflow ends at <c>A</c>, the first column the format has, and
/// the empty columns between <c>A</c> and the first cell take a right-aligned label as they do on the screen. The
/// same holds rightwards at <c>XFD</c>, so the flag requires a column to exist past the edge
/// (<c>trim.Last &lt; </c><see cref="CellRef.MaxColumn"/>): an edge the <em>format</em> draws is as
/// faithful as one the workbook drew.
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
    /// <b>Turned and stacked text is not this section's.</b> A slanted one runs over the cells beside it whatever they
    /// hold, and a stacked one ends with its cell (§8.6 step 5, measured).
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
    /// <param name="overLeftPt">How far the text runs past the cell's left edge: past the page the walk goes no further than that.</param>
    /// <param name="overRightPt">The same on the right.</param>
    /// <returns>The admitted widths and counts; <see cref="SpillExtent.None"/> when nothing admits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="site"/> is <see langword="null"/>.</exception>
    internal static SpillExtent Extend(CellSite site, SpillSides sides, double overLeftPt = 0.0, double overRightPt = 0.0)
    {
        ArgumentNullException.ThrowIfNull(site);

        if (!sides.Any)
        {
            return SpillExtent.None;
        }

        int own = site.Cell.Ref.Col1;
        (double leftPt, int leftColumns, _) = sides.Left
            ? Walk(site, own - 1, site.FirstColumn, 1, overLeftPt, step: -1)
            : (0.0, 0, false);
        int end = Math.Max(site.LastColumn, site.TrimmedColumns?.Last ?? CellRef.MaxColumn);
        (double rightPt, int rightColumns, bool rightAtEnd) = sides.Right
            ? Walk(site, own + 1, site.LastColumn, end, overRightPt, step: 1)
            : (0.0, 0, false);

        return new SpillExtent(
            leftPt,
            rightPt,
            leftColumns,
            rightColumns,
            rightAtEnd && site.TrimmedColumns is not null && end < CellRef.MaxColumn);
    }

    /// <summary>How wide the cells are, on the left of a cell, that its text really runs over.</summary>
    /// <param name="site">The cell.</param>
    /// <param name="overLeftPt">How far the text runs over on the left.</param>
    /// <returns>Their width; 0 where the text stays in its cell, or the first neighbour refuses it.</returns>
    internal static double ReachedLeftPt(CellSite site, double overLeftPt) =>
        overLeftPt > 0.0 ? Walk(site, site.Cell.Ref.Col1 - 1, site.Cell.Ref.Col1, 1, overLeftPt, step: -1).WidthPt : 0.0;

    /// <summary>One side's walk, from the first neighbour over the page's edge to the end of the text.</summary>
    /// <param name="site">The spilling cell.</param>
    /// <param name="from">The first neighbour — the column beside the cell, on this side.</param>
    /// <param name="page">The last column of the page segment on this side: up to there the walk goes in any case.</param>
    /// <param name="end">The last column there is on this side: the range's, or the format's.</param>
    /// <param name="overPt">How far the text runs over on this side; past the page the walk ends where that is covered.</param>
    /// <param name="step"><c>+1</c> rightwards, <c>-1</c> leftwards.</param>
    /// <returns>
    /// The admitted width and column count, and whether the walk ran out of columns at <paramref name="end"/>, which is
    /// neither a neighbour that refused nor the end of the text.
    /// </returns>
    private static (double WidthPt, int Columns, bool AtEnd) Walk(CellSite site, int from, int page, int end, double overPt, int step)
    {
        double widthPt = 0.0;
        int columns = 0;

        for (int column = from; (end - column) * step >= 0; column += step)
        {
            if ((column - page) * step > 0 && widthPt >= overPt)
            {
                return (widthPt, columns, AtEnd: false);
            }

            // "width 0 blocks nothing — skip over it, it contributes 0 width": a hidden column is
            // neither admitted nor the first non-admitting cell, so the walk passes over it.
            double columnWidth = CellContentLayout.ColumnWidth(site.Grid, column);
            if (columnWidth <= 0.0)
            {
                // The whole run of them at once, but for the one behind the page's edge: there the text may have ended.
                int lastHidden = CellContentLayout.NextShown(site.Grid, column + step, step) - step;
                column = (page - column) * step >= 0 && (lastHidden - page) * step > 0 ? page : lastHidden;
                continue;
            }

            if (!Admits(site, column))
            {
                return (widthPt, columns, AtEnd: false);
            }

            widthPt += columnWidth;
            columns++;
        }

        return (widthPt, columns, AtEnd: true);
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

        // "has no value (style-only cells admit spill)": a cell the row does not state has none, and one that is
        // present with nothing but a format has none either. An empty text is a value: the text before a formula
        // that answers "" ends there (measured).
        Cell? neighbour = CenterContinuousRuns.CellAt(site.Row, column);
        return neighbour is null || neighbour.Value is ModelValue.Blank;
    }
}
