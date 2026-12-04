using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §4.2(d) answered from FS-04's evaluation: the bounding rectangle of the cells one sheet's
/// conditional formatting paints a fill, border, icon or data bar on.
/// </summary>
/// <remarks>
/// <para>
/// <b>The seam's real implementation.</b> <see cref="NoConditionalFormatFacets"/> stays what every
/// (a)/(b)/(c) assertion is taken with — a sheet whose used range moves when the two are swapped is
/// a sheet whose (d) contribution is doing something — and this is the other arm of that A/B.
/// </para>
/// <para>
/// <b>The circularity the seam was left open for is not one.</b> <see cref="CfDomain"/> intersects a
/// rule's statistics domain with <em>FS-01 §3's</em> used range — the extent the sheet's cells span
/// — and FS-04 §4 says so in its own words ("and not FS-03 §4.2's trimmed print range, whose clause
/// (d) counts a cell as significant when an evaluated CF rule formats it and would therefore define
/// a rule's domain in terms of its own output"). That paragraph landed after the seam did, so the
/// seam's own remarks still describe the two passes as mutually referential; they are not.
/// Evaluation is a pure function of (sheet, styles, context, limits), §4.2(d) reads its output, and
/// each pass runs once in that order. FS-04 §7's pipeline depends on §4 the other way round — it
/// walks the sheet's <c>RenderedCells</c>, which §4 decides — and this pass deliberately does not go
/// through it, which is what keeps that dependence one-directional.
/// </para>
/// <para>
/// <b>Which cells (d) is asked about is FS-03 OPEN-23</b>, and the reading implemented is "the
/// rules' ranges intersected with FS-01 §3's used range". §4.2(d) states no clip, and taken
/// unclipped a <c>containsBlanks</c> rule over a whole column would make the print range 1 048 576
/// rows of blank pages — the explosion §4.2's own row/column carve-out exists to stop, and the
/// deviation FS-04's W2509 already names ("whole-column CF range evaluated over rendered cells
/// only"). Clipping to the extent is the only candidate that is a function of the input alone, and
/// it is the clip FS-04 §4 already applies to the same rules for the same reason. The row's
/// discovery task is in FS-03's Open-decisions table.
/// </para>
/// <para>
/// <b>Why the walk cannot degenerate.</b> Two guards, because FS-04 §8's three caps do not end a
/// walk the same way, and the difference is not a detail.
/// </para>
/// <list type="number">
/// <item><description><b>The budget.</b> Every cell handed to <see cref="CfEvaluator.Evaluate(CellRef)"/>
/// lies inside the ranges of a rule that is neither refused nor skipped nor filtered out, so that
/// rule is reached, <c>CfCaps.MayEvaluate</c> is called for it, and the cell costs at least one unit
/// of §8's per-sheet evaluation budget (<c>RENDLIO_MAX_CF_EVALUATIONS</c>, 10 000 000 by default).
/// Once it is spent, nothing can be evaluated at any index and the walk stops
/// (<c>CfCaps.Exhausted</c>).</description></item>
/// <item><description><b>The rule's own index.</b> The budget argument does <em>not</em> cover the
/// domain cap, which fires through <c>CfCaps.MeterDomain</c> and refuses the rule <em>before</em>
/// the counter is incremented — so it charges nothing and leaves <c>Exhausted</c> false. It is also
/// the cap that fires on exactly the rectangles that need bounding, since a rule's rectangle is over
/// four million cells precisely when its domain is. So the walk asks whether the rule it is walking
/// is still live (<c>at &gt;= CfCaps.SkipFrom</c>), per row and per cell.</description></item>
/// </list>
/// <para>
/// Between them every cell handed to the evaluator costs a unit of §8's budget, so
/// <c>CellsWalked</c> is bounded by that budget. <b>That is a bound on the cells and not on the
/// loops</b>, and the difference is the whole of this type's cost argument: a prune that skips a
/// cell skips its charge too, so a loop that skips <em>one row or one column at a time</em> does
/// work no cap meters. Measured, the row loop cost the same area restated in one <c>@sqref</c> the
/// extent's row count in unmetered iterations apiece — up to 1 048 576 of them for one unit of the
/// budget — while the rectangle, <c>CellsWalked</c> and <c>CfCaps.Evaluations</c> all stood still.
/// So neither loop skips a step at a time: each leaves a covered run in <b>one</b> step, which is
/// sound because <c>Covers</c>'s two tests are independent, and makes every iteration either a
/// charged cell or one of at most one skip — per rectangle for the rows, per row for the columns:
/// </para>
/// <list type="bullet">
/// <item><description><c>RowsVisited</c> is at most <c>CellsWalked</c> plus one per clipped area
/// walked (every row that enters the column loop charges a cell there, and after a band is jumped
/// the rectangle's last row is behind the walk for the rest of that area).</description></item>
/// <item><description><c>ColumnsVisited</c> is at most twice <c>CellsWalked</c> (a covered run ends
/// at the rectangle's right edge, and painting a cell can only move that edge to the column just
/// walked).</description></item>
/// </list>
/// <para>
/// The work is therefore a function of §8's documented, tunable budget and of how many areas the
/// sheet's own <c>@sqref</c>s declare — and of <b>nothing about what those areas cover</b>. A whole
/// column costs the extent, not the column; the same area restated ten thousand times costs ten
/// thousand steps, not ten thousand times its extent. The three counters are published for exactly
/// this claim, because §8's evaluation counter is a proxy for none of them.
/// </para>
/// <para>
/// <b>Three prunes keep the common case far below that ceiling</b>, and each is exact rather than
/// approximate. The clip above. A rule that cannot claim one of (d)'s four <em>at any cell</em> is
/// not walked at all (<c>CanPaint</c>) — which is what stops a whole-column <c>expression</c> rule,
/// a <c>colorScale</c> outside §5.8's stop counts, or one whose dxf is font-only, from walking a
/// million cells for an answer settled before the first of them. And a cell already inside the
/// running rectangle cannot move a bounding box, so the run it lies in is skipped — as a band of
/// rows where whole spans are inside, and as a run of columns where they are not.
/// </para>
/// <para>
/// <b>The budget is shared with FS-04 §7's paint pass</b>, and that is §8's own word: the cap is
/// "per sheet", so a second meter for this pass would be a second limits mechanism. It follows that
/// a sheet whose (d) pass spends the budget has none left for §7 — which is the honest accounting,
/// because both passes are evaluations of the same sheet.
/// </para>
/// <para>
/// <b>Answered once.</b> The rectangle is memoised, so asking twice neither double-spends §7's
/// budget nor can answer differently once a cap has fired.
/// </para>
/// </remarks>
internal sealed class CfPaintedBounds : IConditionalFormatFacets
{
    private readonly CfEvaluator _evaluator;
    private readonly Lazy<CellRange?> _painted;
    private long _cellsWalked;
    private long _rowsVisited;
    private long _columnsVisited;

    /// <summary>Binds §4.2(d) to one sheet's evaluation. Nothing is walked until something asks.</summary>
    /// <param name="evaluator">
    /// The FS-04 §3 evaluator for the sheet §4.2 is working on, built by
    /// <see cref="CfEvaluator.Create"/> from the same sheet, style table and report.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> is <see langword="null"/>.</exception>
    internal CfPaintedBounds(CfEvaluator evaluator)
    {
        ArgumentNullException.ThrowIfNull(evaluator);

        _evaluator = evaluator;
        _painted = new Lazy<CellRange?>(Walk);
    }

    /// <summary>
    /// How many cells the walk has handed to <see cref="CfEvaluator.Evaluate(CellRef)"/> — the one
    /// quantity §8's budget bounds directly, and the one the other two are stated against.
    /// </summary>
    /// <remarks>
    /// Published because FS-04 §8's evaluation counter is <b>not</b> a proxy for it, and reading it
    /// as one is how the bound came to be argued and not held: a cap that fires through
    /// <c>CfCaps.MeterDomain</c> refuses the rule <em>before</em> the counter is incremented, so a
    /// walk spinning over four million cells for nothing leaves <c>CfCaps.Evaluations</c> exactly
    /// where it was. A bounded-work assertion has to read the work.
    /// </remarks>
    internal long CellsWalked => Interlocked.Read(ref _cellsWalked);

    /// <summary>
    /// How many times the walk's <em>row</em> loop has iterated, over every rectangle of every rule
    /// — the quantity that loop's bound is on.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Published against the same mistake as <see cref="CellsWalked"/>, one level up.
    /// <see cref="CellsWalked"/> is incremented inside the column loop, and the covered-band jump
    /// leaves a row without ever entering that loop — so a row loop doing work no cap meters leaves
    /// <see cref="CellsWalked"/>, <c>CfCaps.Evaluations</c>, the rectangle and the warning count all
    /// exactly where they were. That is not a hypothetical: it is how the same area restated in one
    /// <c>@sqref</c> came to buy the extent's row count in free iterations apiece, and this counter
    /// is the only quantity in which either the jump or the per-row <c>Spent</c> check is visible.
    /// </para>
    /// <para>
    /// It counts <em>iterations</em> and not rows, which is the point: a covered band is one
    /// iteration however many rows it spans, and the gap between this and the band's height is the
    /// whole of what the jump buys.
    /// </para>
    /// </remarks>
    internal long RowsVisited => Interlocked.Read(ref _rowsVisited);

    /// <summary>
    /// How many times the walk's <em>column</em> loop has iterated — <see cref="RowsVisited"/>'s
    /// counterpart one level down, and the quantity between it and <see cref="CellsWalked"/>.
    /// </summary>
    /// <remarks>
    /// A covered column is skipped before <see cref="CellsWalked"/> is incremented, so that counter
    /// cannot see the column loop's own way to degenerate — a row whose span runs one column past
    /// the rectangle meets the covered run for every column of it and charges for one. The run is
    /// left in a single step for that reason, and this is where the step is measurable.
    /// </remarks>
    internal long ColumnsVisited => Interlocked.Read(ref _columnsVisited);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <paramref name="sheet"/> is not the sheet this instance's evaluator was built for. FS-04 §4's
    /// statistics, §8's caps and §3's rule list are all that sheet's, so answering for another one
    /// would be a rectangle over the wrong grid rather than a wrong rectangle.
    /// </exception>
    public CellRange? PaintedBounds(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        if (!ReferenceEquals(sheet, _evaluator.Sheet))
        {
            throw new ArgumentException(
                "The sheet is not the one this evaluator was built for; FS-04's rules, statistics "
                + "and caps are per sheet.",
                nameof(sheet));
        }

        return _painted.Value;
    }

    /// <summary>The rectangle, computed once.</summary>
    private CellRange? Walk()
    {
        // FS-01 §3's used range — OPEN-23's clip. Null is a sheet with no cell at all, which has
        // no extent for a rule to paint inside and therefore no (d) contribution: the rules may
        // still cover addresses, but every one of them is outside the reading above.
        if (_evaluator.Domain.UsedRange is not CellRange extent)
        {
            return null;
        }

        CfCaps caps = _evaluator.Caps;
        IReadOnlyList<CfCompiledRule> rules = _evaluator.Compiled;
        CellRange? painted = null;

        for (int at = 0; at < rules.Count; at++)
        {
            // §8, and the walk's bound. `SkipFrom` only ever falls, and the list is in §3 step 2's
            // priority order, so an index at or past it means this rule and every rule below it are
            // out of the run — there is no cell left that any rule can paint.
            if (at >= caps.SkipFrom)
            {
                break;
            }

            // A rule that cannot claim one of (d)'s four at any cell of any sheet contributes no
            // rectangle, so its ranges are not walked. A cell only such rules cover is a cell
            // Evaluate would answer for and (d) would then decline — the skip changes the work and
            // not the answer, which CanPaint's own remarks argue.
            if (!CanPaint(rules[at]))
            {
                continue;
            }

            foreach (CellRange range in rules[at].Rule.Ranges)
            {
                if (Clip(range, extent) is not CellRange clipped)
                {
                    continue;
                }

                WalkRectangle(at, clipped, caps, ref painted);

                // Nothing is left to walk in either arm. `Exhausted` refuses every rule at every
                // index; and `at >= SkipFrom` means this rule is out of the run, which settles every
                // later one too — the index only ever falls, so no `at' > at` can be below it.
                if (Spent(caps, at))
                {
                    return painted;
                }
            }
        }

        return painted;
    }

    /// <summary>Extends <paramref name="painted"/> by every cell of one clipped range (d) claims.</summary>
    /// <remarks>
    /// Rows ascending then columns ascending, which with the rule order above is the whole of this
    /// pass's iteration order — FS-00 §3 R4 wants one that does not depend on a hash seed or a
    /// thread, and the answer is a bounding box, so the order changes only the work and never the
    /// rectangle.
    /// </remarks>
    private void WalkRectangle(int at, CellRange clipped, CfCaps caps, ref CellRange? painted)
    {
        for (int row = clipped.From.Row1; row <= clipped.To.Row1; row++)
        {
            // Asked per row as well as per cell, because the jump below is an exit the inner loop
            // never reaches: a rectangle whose remaining rows are all covered would otherwise take
            // one more iteration after the caps had closed the rule.
            if (Spent(caps, at))
            {
                return;
            }

            Interlocked.Increment(ref _rowsVisited);

            // The row's whole span is already inside the rectangle, and so is every row of it down
            // to the rectangle's last: nothing in any of them can move a corner. So the walk leaves
            // the covered band in ONE step — `row` lands on its last row and the loop's own
            // increment resumes below it. Skipping a row at a time instead is what made this loop's
            // work a function of the area's extent rather than of the cells it reaches.
            if (painted is { } band && Covers(band, row, clipped.From.Col1, clipped.To.Col1))
            {
                row = band.To.Row1;
                continue;
            }

            for (int column = clipped.From.Col1; column <= clipped.To.Col1; column++)
            {
                Interlocked.Increment(ref _columnsVisited);

                // The same jump one level down, and needed for the same reason: `Covers`'s row test
                // does not read the column, so the covered columns of a row are the contiguous run
                // ending at the rectangle's right edge, and the walk leaves it in one step.
                if (painted is { } inside && Covers(inside, row, column, column))
                {
                    column = inside.To.Col1;
                    continue;
                }

                // §8 again, per cell, and this is the walk's bound rather than a courtesy. Both
                // arms are load-bearing and they catch different orders — see Spent.
                if (Spent(caps, at))
                {
                    return;
                }

                Interlocked.Increment(ref _cellsWalked);

                var cell = new CellRef(row, column);
                if (_evaluator.Evaluate(cell).AppliesVisibleFormatting)
                {
                    Extend(ref painted, cell);
                }
            }
        }
    }

    /// <summary>
    /// Whether a rule could claim one of §4.2(d)'s four at some cell — decided from the rule alone,
    /// before a cell is looked at.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why it is sound to skip a rule this declines.</b> Take a cell only such rules cover.
    /// <see cref="CfEvaluator.Evaluate(CellRef)"/> would still run the whole priority order for it, but every
    /// rule it can reach there is one of these — so no data bar, no icon and no fill-or-border claim
    /// comes back, and <see cref="CfResolvedFacets.AppliesVisibleFormatting"/> is false. A cell that
    /// <em>is</em> covered by a rule this accepts is walked for that rule and evaluated in full,
    /// candidate list and <c>stopIfTrue</c> truncation included. So the filter chooses which cells
    /// to ask about and never what the answer is.
    /// </para>
    /// <para>
    /// <b>What it declines.</b> A
    /// <c>colorScale</c> whose stop count is outside §5.8's 2 or 3: reported
    /// unsupported, not marked refused, and declined at every cell because there is no ramp. A rule
    /// §4 or §5.10 refused outright. And the case §4.2(d) is specifically about: a rule whose
    /// <c>@dxfId</c> claims only font or number-format properties, which changes nothing a cell with
    /// no content has to show — (d)'s counterpart to §4.2(b)'s "font-only or number-format-only
    /// styling does not count".
    /// </para>
    /// <para>
    /// <b>An <c>expression</c> rule is no longer declined, and the reason it used to be is the
    /// reason it cannot be.</b> This arm read "whose condition this build does not evaluate (§5.11)
    /// and which <see cref="CfMatcher"/> declines at every cell" — true while §5.11 had no engine
    /// seam and false from the commit that gave it one. Such a rule claims facets from its own
    /// <c>@dxfId</c> like every other non-visual kind, so it can move this rectangle, and declining
    /// it would trim the print range by a cell FS-03 §4.2(d) counts as significant — silently, which
    /// FS-00 §7 makes the defect. It therefore takes the default arm's test: does its dxf claim one
    /// of (d)'s four? The price is the one FS-11 §2.7 (f) already states and <b>OPEN-14</b> holds
    /// open for measurement — this pass asks the engine about cells §7's walk might not reach, so
    /// §8's per-sheet budget is reached sooner than §7 alone would reach it. It is bounded by that
    /// same budget, which is what the cost argument above rests on and is unmoved: a pair the engine
    /// is asked about is a pair §8 charged.
    /// </para>
    /// <para>
    /// <b>What it accepts without looking further.</b> A <c>colorScale</c> §5.8 does define an
    /// <c>m</c> for. Whether its ramp then <em>builds</em> depends on §4's statistics, and forcing
    /// that here would buy exactly the walk §8's domain cap exists to meter — so the test reads the
    /// parsed element and stops, and a ramp that a threshold with no §4 value would defeat is
    /// conservatively accepted. Same for a <c>dataBar</c> or <c>iconSet</c> that states its child
    /// element: whether the cell holds a number is the cell's business. Being conservative here
    /// costs work rather than correctness; being conservative about the <em>arity</em> cost a
    /// million evaluations per whole-column rule, which is why that half is decided.
    /// </para>
    /// </remarks>
    private static bool CanPaint(CfCompiledRule compiled)
    {
        if (compiled.Refused)
        {
            return false;
        }

        return compiled.Rule.Type switch
        {
            // §3 step 5's three visual kinds paint from their own child element and never from a
            // dxf — Evaluate's switch gives each of them its own arm, and none of those arms reads
            // compiled.Dxf. A rule of one of these types stating no child element paints nothing.
            CfRuleType.DataBar => compiled.Rule.DataBar is not null,
            CfRuleType.IconSet => compiled.Rule.IconSet is not null,

            // §5.8 defines the thresholds for 2 or 3 cfvos with a matching colour count and for
            // nothing else, and FS-01's reader keeps every other shape so that §5.8 is what decides
            // (OPEN-30). A rule outside it is reported unsupported but is NOT marked refused, so
            // this is the arm that has to decline it. The test reads the parsed element only — it
            // does not force the ramp, so the paragraph below still holds.
            CfRuleType.ColorScale => CfColorScaleRamp.IsApplicable(compiled.Rule.ColorScale),

            _ => compiled.Dxf is DxfRecord dxf
                && CfDxfFacets.Of(dxf).Any(CfDxfFacets.PaintsUnderUsedRangeTrimming),
        };
    }

    /// <summary>
    /// Whether §8 has closed the rule at <paramref name="at"/> — the two ways the walk of one
    /// rule's rectangle ends early.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>It has to be asked of the rule being walked, not of the sheet.</b>
    /// <see cref="CfCaps.SkipFrom"/> lands on the <em>tripping rule's own index</em>, so a cap that
    /// fires on rule 3 leaves it at 3, and a guard reading only <c>SkipFrom == 0</c> sees a sheet
    /// that is still going while the very rectangle it is walking has been taken out of the run.
    /// </para>
    /// <para>
    /// <b>And the counter cannot stand in for it.</b> The domain cap fires through
    /// <c>CfCaps.MeterDomain</c>, which refuses the rule <em>before</em> the evaluation counter is
    /// incremented — so it charges nothing, <see cref="CfCaps.Exhausted"/> stays false, and the
    /// "every cell costs a unit of the budget" argument that bounds this walk simply does not apply
    /// to it. That is the one cap for which it matters most: a rule's rectangle is over four million
    /// cells precisely when its domain is, and the domain cap is what fires on exactly those.
    /// </para>
    /// <para>
    /// <c>at &gt;= SkipFrom</c> subsumes the old <c>SkipFrom == 0</c> reading, which was the special
    /// case of a cap that happened to fire on the first rule.
    /// </para>
    /// </remarks>
    private static bool Spent(CfCaps caps, int at) => at >= caps.SkipFrom || caps.Exhausted;

    /// <summary>
    /// One range under OPEN-23's clip, or <see langword="null"/> when it covers no cell of the
    /// sheet's extent.
    /// </summary>
    /// <remarks>
    /// Corners are read either way round, for the reason <see cref="CfRanges.Contains(CellRange, CellRef)"/>
    /// compares them that way: <see cref="CellRange"/> is a public struct a consumer can construct
    /// inverted, and a clip that read <see cref="CellRange.From"/> as the smaller corner would drop
    /// such a range in silence.
    /// </remarks>
    private static CellRange? Clip(CellRange range, CellRange extent)
    {
        int top = Math.Max(Math.Min(range.From.Row1, range.To.Row1), extent.From.Row1);
        int bottom = Math.Min(Math.Max(range.From.Row1, range.To.Row1), extent.To.Row1);
        int left = Math.Max(Math.Min(range.From.Col1, range.To.Col1), extent.From.Col1);
        int right = Math.Min(Math.Max(range.From.Col1, range.To.Col1), extent.To.Col1);

        return top <= bottom && left <= right
            ? new CellRange(new CellRef(top, left), new CellRef(bottom, right))
            : null;
    }

    /// <summary>Whether one row's span between two columns is already inside the running rectangle.</summary>
    /// <remarks>
    /// The two tests are independent — the row test reads no column and the column test reads no
    /// row — which is what lets both loops leave a covered run in one step instead of an iteration
    /// at a time: hold the columns fixed and the rows this answers <see langword="true"/> for are
    /// the interval <c>[From.Row1, To.Row1]</c>, and hold the row fixed and the columns are
    /// <c>[From.Col1, To.Col1]</c>.
    /// </remarks>
    private static bool Covers(CellRange painted, int row, int left, int right) =>
        row >= painted.From.Row1
        && row <= painted.To.Row1
        && left >= painted.From.Col1
        && right <= painted.To.Col1;

    /// <summary>Unions one cell into the running rectangle.</summary>
    private static void Extend(ref CellRange? painted, CellRef cell)
    {
        painted = painted is not { } bounds
            ? new CellRange(cell, cell)
            : new CellRange(
                new CellRef(
                    Math.Min(bounds.From.Row1, cell.Row1),
                    Math.Min(bounds.From.Col1, cell.Col1)),
                new CellRef(
                    Math.Max(bounds.To.Row1, cell.Row1),
                    Math.Max(bounds.To.Col1, cell.Col1)));
    }
}
