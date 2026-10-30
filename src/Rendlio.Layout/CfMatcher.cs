using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5's dispatch: does one rule match one cell's cached value?
/// </summary>
/// <remarks>
/// <para><b>Cached values only.</b> Nothing here evaluates a formula, however small — ADR-002 and
/// FS-04 §5's disposition put every computed operand behind M4's recalc adapter. An
/// <c>expression</c> rule is detected, reported (W2502) and never matched, which is why it also
/// never truncates a cell's candidate list.</para>
/// <para><b>What this child owns and what it declines.</b> §5.1's <c>cellIs</c>, §5.3's four
/// blank/error types and §5.7's ten <c>timePeriod</c> windows are implemented; the three visual
/// kinds are dispatched on §5's own numeric predicate (see <see cref="MatchesVisual"/>); every
/// remaining type belongs to a sibling of the FS-04 front and throws, naming it. The throws are
/// unreachable in production until the §7 pipeline child wires a live conversion, because that
/// child depends on every matcher.</para>
/// <para><b>Why the address and the sheet's values are parameters.</b> §5.1 is the one section
/// whose answer is not a function of the rule and the cell's own value alone: a cell-reference
/// operand is shifted by the evaluated cell's Δ from the rule's anchor and then read off the grid.
/// Every other section here ignores both, and they are still required rather than defaulted so
/// that a caller cannot reach §5.1 without them.</para>
/// </remarks>
internal static class CfMatcher
{
    /// <summary>Whether <paramref name="rule"/> matches a cell holding <paramref name="value"/>.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="value">The cell's cached value — the anchor cell's, for a merged region (§3).</param>
    /// <param name="cell">The evaluated cell C, which §5.1 measures its Δ from.</param>
    /// <param name="values">The sheet's cached values, for §5.1's cell-reference operands.</param>
    /// <param name="context">
    /// The run's reference date and date system, which §5.7 evaluates a <c>timePeriod</c> rule
    /// against. Required for every rule rather than only that one, because which rules a sheet
    /// carries is not a fact the call site should have to inspect before it can ask.
    /// </param>
    /// <returns>Whether it matches.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="NotSupportedException">
    /// The rule's type belongs to a sibling of the FS-04 front that has not landed. The message
    /// names the section that owns it.
    /// </exception>
    internal static bool Matches(
        CfRule rule,
        CellValue value,
        CellRef cell,
        CfSheetValues values,
        CfEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);

        return rule.Type switch
        {
            // §5.1, this child's: the eight operators, the four literal operand shapes and the
            // cell-reference one, with its Δ shift and its wrap. See CfCellIs.
            CfRuleType.CellIs => CfCellIs.Matches(rule, value, cell, values),

            // §5.3, this child's: the four blank/error types, with the `not…` variants as exact
            // negations. An Error cell IS matched by notContainsBlanks — §5.3 says so in the same
            // breath, and it is the one place where reading "not blank" as "has content a user
            // would call content" would silently differ.
            CfRuleType.ContainsBlanks => IsBlank(value),
            CfRuleType.NotContainsBlanks => !IsBlank(value),
            CfRuleType.ContainsErrors => IsError(value),
            CfRuleType.NotContainsErrors => !IsError(value),

            // §5.7, this child's: the ten windows of its table, anchored at the run's reference
            // date. The rule is *always* reported approximated with W2503 whatever it answers here
            // — that happens once, when the sheet's rules are collected (CfRuleCollection), for the
            // same reason W2504 does: it is a fact about the rule and not about a cell.
            CfRuleType.TimePeriod => CfTimePeriod.Matches(rule.TimePeriod, value, context),

            // §5: "expression = M4 (unsupported + W2502 at M1, still detected and reported)". The
            // rule stays in the sheet's sorted list and never matches, so it can neither claim a
            // facet nor stopIfTrue-truncate a cell's candidates — which is what "rule not applied"
            // means for a rule whose own truncation would otherwise be an effect.
            CfRuleType.Expression => false,

            // §5.8, §5.9 and §5.10 each state the same match predicate for their kind, and only
            // the maths after it is a sibling's. See MatchesVisual.
            CfRuleType.ColorScale or CfRuleType.DataBar or CfRuleType.IconSet => MatchesVisual(value),

            CfRuleType.ContainsText
                or CfRuleType.NotContainsText
                or CfRuleType.BeginsWith
                or CfRuleType.EndsWith => throw NotLanded(rule.Type, "§5.2 (text rules)"),
            CfRuleType.DuplicateValues or CfRuleType.UniqueValues =>
                throw NotLanded(rule.Type, "§5.4 (duplicateValues/uniqueValues)"),
            CfRuleType.Top10 => throw NotLanded(rule.Type, "§5.5 (top10)"),
            CfRuleType.AboveAverage => throw NotLanded(rule.Type, "§5.6 (aboveAverage)"),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule.Type, "Not an FS-04 §5 rule type."),
        };
    }

    /// <summary>
    /// §5.3's blank test: the cell is <see cref="CellValue.Blank"/>, or it is text consisting
    /// solely of <c>U+0020</c> characters — the empty string included.
    /// </summary>
    /// <param name="value">The cell's cached value.</param>
    /// <returns>Whether §5.3 calls it blank.</returns>
    /// <remarks>
    /// <b>U+0020 and nothing else.</b> Not <see cref="string.IsNullOrWhiteSpace(string)"/>, which
    /// would also swallow a tab, a non-breaking space and every other Unicode space separator —
    /// none of which §5.3 names. A number, a boolean and an error are never blank whatever they
    /// display as.
    /// </remarks>
    internal static bool IsBlank(CellValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value switch
        {
            CellValue.Blank => true,
            CellValue.Text text => IsSpacesOnly(text.Value),
            _ => false,
        };
    }

    /// <summary>§5.3's error test: the cell's value is any error kind.</summary>
    /// <param name="value">The cell's cached value.</param>
    /// <returns>Whether it is an error.</returns>
    /// <remarks>
    /// Every kind, including FS-01 §4.3's <see cref="CellError.Unknown"/>: §5.3 says "any Error
    /// kind", and a literal outside §4.3's table is one the file wrote as <c>t="e"</c> and Rendlio
    /// renders as its own text.
    /// </remarks>
    internal static bool IsError(CellValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value is CellValue.Error;
    }

    /// <summary>
    /// The match predicate the three visual kinds share: the cell's cached value is a number.
    /// </summary>
    /// <param name="value">The cell's cached value.</param>
    /// <returns>Whether the kind applies to this cell.</returns>
    /// <remarks>
    /// <para>Stated once each by §5.8 ("only numeric cells receive a fill"), §5.9 (whose
    /// <c>u(v)</c> is defined over a number) and §5.10 ("non-numeric cells get no icon"), so this
    /// is FS text rather than an inference — and it is the whole of what §3 steps 4 and 5 need,
    /// which are this child's: which rule of each kind wins a cell, and whether a
    /// <c>stopIfTrue</c> on it is ignored.</para>
    /// <para><b>The maths after the predicate is not here.</b> §4's cfvo resolution and its
    /// W2505/W2501, §5.8's interpolation, §5.9's bar arithmetic and W2506, §5.10's threshold walk
    /// and W2507/W2508 all belong to their own children of the front. A rule those sections would
    /// refuse — a malformed cfvo, an unknown icon set — therefore still matches here and will stop
    /// matching when the section that refuses it lands. Nothing downstream is misled in the
    /// meantime: the plan slots this produces carry the rule and the value only, and no colour,
    /// glyph or geometry is invented for them.</para>
    /// </remarks>
    internal static bool MatchesVisual(CellValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value is CellValue.Number;
    }

    /// <summary>The cached value as a number, when §5.8–§5.10's predicate holds.</summary>
    /// <param name="value">The cell's cached value.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    internal static double? AsNumber(CellValue value) =>
        value is CellValue.Number number ? number.Value : null;

    /// <summary>A cell's text as one string — the runs concatenated in document order.</summary>
    /// <param name="text">The rich text (FS-01 §5).</param>
    /// <returns>The characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <remarks>
    /// §5.1 compares "the two strings", §5.2 searches one and §5.4 keys on one, and none of the
    /// three distinguishes runs — a cell whose formatting splits <c>"abc"</c> into <c>"a"</c> +
    /// <c>"bc"</c> holds the same text as one that does not, and reading it otherwise would make a
    /// match depend on where a producer happened to break a run.
    /// </remarks>
    internal static string PlainText(RichText text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text.Runs.Count switch
        {
            0 => string.Empty,
            1 => text.Runs[0].Text,
            _ => string.Concat(text.Runs.Select(static run => run.Text)),
        };
    }

    private static bool IsSpacesOnly(RichText text)
    {
        foreach (RichRun run in text.Runs)
        {
            foreach (char character in run.Text)
            {
                if (character != ' ')
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static NotSupportedException NotLanded(CfRuleType type, string owner) => new(
        $"FS-04 {owner} owns the '{type}' matcher and has not landed. "
        + "The §7 evaluation pipeline depends on every matcher, so no conversion reaches this.");
}
