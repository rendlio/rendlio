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
/// <b>Why the walk cannot degenerate.</b> Every cell it hands to <see cref="CfEvaluator.Evaluate"/>
/// lies inside the ranges of a rule that is neither refused nor skipped, so that rule is reached,
/// <c>CfCaps.MayEvaluate</c> is called for it, and the cell costs <b>at least one</b> unit of FS-04
/// §8's per-sheet evaluation budget (<c>RENDLIO_MAX_CF_EVALUATIONS</c>, 10 000 000 by default).
/// Once that budget is spent nothing can be evaluated at any index, the walk asks
/// (<c>CfCaps.Exhausted</c>) and stops. The number of evaluations this pass can perform is
/// therefore bounded by that documented, tunable cap and by nothing about the file — a whole-column
/// <c>@sqref</c> included.
/// </para>
/// <para>
/// <b>Three prunes keep the common case far below that ceiling</b>, and each is exact rather than
/// approximate. The clip above. A rule that cannot claim one of (d)'s four <em>at any cell</em> is
/// not walked at all (<c>CanPaint</c>) — which is what stops a whole-column <c>expression</c> rule,
/// or one whose dxf is font-only, from costing a million evaluations for an answer settled before
/// the first of them. And a cell already inside the running rectangle cannot move a bounding box,
/// so it is skipped — a row at a time where the whole span is inside.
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

                WalkRectangle(clipped, caps, ref painted);

                if (Spent(caps))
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
    private void WalkRectangle(CellRange clipped, CfCaps caps, ref CellRange? painted)
    {
        for (int row = clipped.From.Row1; row <= clipped.To.Row1; row++)
        {
            // The row's whole span is already inside the rectangle: nothing in it can move a corner,
            // so the row is skipped as a unit rather than a cell at a time. This is the prune that
            // keeps a rule stated twice, or two rules over one block, from costing two walks.
            if (Covers(painted, row, clipped.From.Col1, clipped.To.Col1))
            {
                continue;
            }

            for (int column = clipped.From.Col1; column <= clipped.To.Col1; column++)
            {
                if (Covers(painted, row, column, column))
                {
                    continue;
                }

                // §8 again, per cell, and this is the walk's bound rather than a courtesy: the cell
                // about to be evaluated costs at least one unit of the sheet's evaluation budget,
                // so a walk that stops the moment the budget is spent cannot perform more
                // evaluations than the budget allows — whatever the @sqref says.
                if (Spent(caps))
                {
                    return;
                }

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
    /// <see cref="CfEvaluator.Evaluate"/> would still run the whole priority order for it, but every
    /// rule it can reach there is one of these — so no data bar, no icon and no fill-or-border claim
    /// comes back, and <see cref="CfResolvedFacets.AppliesVisibleFormatting"/> is false. A cell that
    /// <em>is</em> covered by a rule this accepts is walked for that rule and evaluated in full,
    /// candidate list and <c>stopIfTrue</c> truncation included. So the filter chooses which cells
    /// to ask about and never what the answer is.
    /// </para>
    /// <para>
    /// <b>What it declines.</b> An <c>expression</c> rule, which needs a recalculated value (§5,
    /// M4) and which <see cref="CfMatcher"/> declines at every cell — the shape that would otherwise
    /// cost one evaluation per covered cell for an answer settled before any of them. A rule §4 or
    /// §5.10 refused outright. And the case §4.2(d) is specifically about: a rule whose
    /// <c>@dxfId</c> claims only font or number-format properties, which changes nothing a cell with
    /// no content has to show — (d)'s counterpart to §4.2(b)'s "font-only or number-format-only
    /// styling does not count".
    /// </para>
    /// <para>
    /// <b>What it accepts without looking further.</b> A <c>colorScale</c>, whose fill claim depends
    /// on a ramp that §4's statistics walk builds — forcing it here would buy exactly the walk §8's
    /// domain cap exists to meter, and being conservative costs work rather than correctness. Same
    /// for a <c>dataBar</c> or <c>iconSet</c> that states its child element: whether the cell holds
    /// a number is the cell's business.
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
            CfRuleType.Expression => false,

            // §3 step 5's three visual kinds paint from their own child element and never from a
            // dxf — Evaluate's switch gives each of them its own arm, and none of those arms reads
            // compiled.Dxf. A rule of one of these types stating no child element paints nothing.
            CfRuleType.DataBar => compiled.Rule.DataBar is not null,
            CfRuleType.IconSet => compiled.Rule.IconSet is not null,
            CfRuleType.ColorScale => true,

            _ => compiled.Dxf is DxfRecord dxf
                && CfDxfFacets.Of(dxf).Any(CfDxfFacets.PaintsUnderUsedRangeTrimming),
        };
    }

    /// <summary>
    /// Whether §8 leaves any cell that a rule could still paint — the two ways the walk ends early.
    /// </summary>
    /// <remarks>
    /// <c>SkipFrom == 0</c> is every rule skipped, which the rule-count and domain caps reach by
    /// lowering the index; <c>Exhausted</c> is the evaluation budget spent, which refuses every
    /// rule whatever the index is. The second is not implied by the first — a budget spent while
    /// rule 5 was being metered leaves <c>SkipFrom</c> at 5 with rules 0–4 nominally live and
    /// nothing left to spend on them — so both are asked.
    /// </remarks>
    private static bool Spent(CfCaps caps) => caps.SkipFrom == 0 || caps.Exhausted;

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
    private static bool Covers(CellRange? painted, int row, int left, int right) =>
        painted is { } bounds
        && row >= bounds.From.Row1
        && row <= bounds.To.Row1
        && left >= bounds.From.Col1
        && right <= bounds.To.Col1;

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
