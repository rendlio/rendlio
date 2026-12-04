using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// Everything FS-04 §5 needs about the sheet under evaluation that is neither the rule nor the
/// evaluated cell's own value.
/// </summary>
/// <param name="Values">The sheet's cached values, for §5.1's cell-reference operands.</param>
/// <param name="Text">§5.2's cell-text derivation, built once per sheet.</param>
/// <param name="Evaluation">
/// The run's reference date and date system, which §5.7 evaluates a <c>timePeriod</c> rule against.
/// The public record <see cref="CfEvaluationContext"/> unchanged, carried rather than restated: it
/// is on this assembly's published surface and a caller composes it from
/// <c>RenderOptions.ReferenceDateTime</c>.
/// </param>
/// <param name="Report">
/// The run accumulator, for the one occurrence §5 decides <em>at a cell</em>: FS-04 <b>Open 43</b>'s
/// Text and Empty results, which §5.11 counts <c>approximated</c> "once, with the row named in the
/// detail". Every other entry FS-04 owes is a fact about a rule and is raised when the sheet's rules
/// are collected — see <see cref="CfSheetEvaluation"/>'s remarks, whose one stated exception was
/// §8's W2512 and is now two.
/// </param>
/// <param name="SheetName">The sheet, for that occurrence's location.</param>
/// <remarks>
/// One object rather than one parameter each, because the sections that share this dispatch keep
/// asking for more of the same kind, and a positional parameter per section changes this signature
/// once per sibling. §5.7 is the first section to prove it: its reference date joined as a member,
/// and no call site's arity moved. Per-<em>rule</em> precomputation is not this type's: it goes on
/// <see cref="CfCompiledRule"/>, where §5.4's <see cref="CfDuplicateKeys"/> and the §7 statistics
/// slot §5.5 and §5.6 read both sit — which is why neither of those two sections asks this record
/// for anything.
/// </remarks>
internal sealed record CfMatchContext(
    CfSheetValues Values,
    CfCellText Text,
    CfEvaluationContext Evaluation,
    ReportBuilder Report,
    string SheetName);

/// <summary>
/// FS-04 §5's dispatch: does one rule match one cell's cached value?
/// </summary>
/// <remarks>
/// <para><b>Cached values only.</b> Nothing here evaluates a formula, however small — ADR-002 and
/// FS-04 §5's disposition put every computed operand behind M4's recalc adapter. An
/// <c>expression</c> rule is detected, reported (W2502) and never matched, which is why it also
/// never truncates a cell's candidate list.</para>
/// <para><b>What this dispatch owns.</b> §5.1's <c>cellIs</c>, §5.2's four text types, §5.3's four
/// blank/error types, §5.4's two duplicate types, §5.5's <c>top10</c>, §5.6's <c>aboveAverage</c>
/// and §5.7's ten <c>timePeriod</c> windows are implemented; the three visual kinds are dispatched
/// on §5's own numeric predicate (see <see cref="MatchesVisual"/>), and the maths after that
/// predicate belongs to §5.8–§5.10's own children. Every one of §5's eighteen types now answers
/// here.</para>
/// <para><b>Why the address and the sheet's context are parameters.</b> §5.1 is the one section
/// whose answer is not a function of the rule and the cell's own value alone: a cell-reference
/// operand is shifted by the evaluated cell's Δ from the rule's anchor and then read off the grid.
/// §5.2 reads the sheet's cell-text derivation from the same context, and §5.7 reads the run's
/// reference date from it — FS-00 §3 R4 bars reading a clock here, so a caller supplies it. All are
/// required rather than defaulted so that a caller cannot reach any of those sections without
/// them.</para>
/// <para><b>§5's global rule holds for every type here except <c>cellIs</c>.</b> "For types other
/// than <c>cellIs</c> and <c>expression</c>, any <c>&lt;formula&gt;</c> children … are IGNORED;
/// semantics come from attributes only" — so no section below other than §5.1 reads
/// <see cref="CfRule.Operands"/>, and the derived <c>NOT(ISERROR(SEARCH(…)))</c> Excel writes beside
/// a <c>containsText</c> rule cannot change what it matches.</para>
/// </remarks>
internal static class CfMatcher
{
    /// <summary>Whether <paramref name="rule"/> matches a cell holding <paramref name="value"/>.</summary>
    /// <param name="rule">The rule, with everything §3 and §5 decide about it before any cell.</param>
    /// <param name="value">The cell's cached value — the anchor cell's, for a merged region (§3).</param>
    /// <param name="cell">The evaluated cell C, which §5.1 measures its Δ from.</param>
    /// <param name="context">
    /// The sheet's cached values (§5.1), its cell-text derivation (§5.2), and the run's reference
    /// date and date system (§5.7). Required for every rule rather than only the ones that read a
    /// given member, because which rules a sheet carries is not a fact the call site should have to
    /// inspect before it can ask.
    /// </param>
    /// <returns>Whether it matches.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static bool Matches(
        CfCompiledRule rule,
        CellValue value,
        CellRef cell,
        CfMatchContext context)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(context);

        return rule.Rule.Type switch
        {
            // §5.1, this child's: the eight operators, the four literal operand shapes, the
            // cell-reference one with its Δ shift and its wrap, and the computed one the external
            // engine answers. See CfCellIs.
            CfRuleType.CellIs => CfCellIs.Matches(rule.Rule, value, cell, context.Values, rule.Prepared),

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
            CfRuleType.TimePeriod => CfTimePeriod.Matches(rule.Rule.TimePeriod, value, context.Evaluation),

            // §5.11, this child's: the rule's condition, evaluated at this cell through the external
            // engine and coerced by that section's four classes. A rule the preflight refused is
            // "not applied" and never reaches here — CfEvaluator skips it on CfCompiledRule.Refused,
            // so it can neither claim a facet nor stopIfTrue-truncate a cell's candidates, which is
            // what "rule not applied" means for a rule whose own truncation would otherwise be an
            // effect. See MatchesExpression.
            CfRuleType.Expression => MatchesExpression(rule, cell, context),

            // §5.8, §5.9 and §5.10 each state the same match predicate for their kind, and only
            // the maths after it is a sibling's. See MatchesVisual.
            CfRuleType.ColorScale or CfRuleType.DataBar or CfRuleType.IconSet => MatchesVisual(value),

            // §5.2, this child's: the needle against the cell's text, both folded. See MatchesText.
            CfRuleType.ContainsText
                or CfRuleType.NotContainsText
                or CfRuleType.BeginsWith
                or CfRuleType.EndsWith => MatchesText(rule.Rule, value, context.Text),

            // §5.4, this child's: the cell's key counted over the rule's own range union. See
            // MatchesDuplicate.
            CfRuleType.DuplicateValues or CfRuleType.UniqueValues => MatchesDuplicate(rule, value),

            // §5.5, this child's: the k-th element of the rule's own §4 domain, sorted the way
            // @bottom asks for, with the ties beyond k included. See CfTop10.
            CfRuleType.Top10 => CfTop10.Matches(rule, value),

            // §5.6, this child's: the mean of that same domain, and the sample standard deviation
            // a @stdDev counts off it. See CfAboveAverage.
            CfRuleType.AboveAverage => CfAboveAverage.Matches(rule, value),

            _ => throw new ArgumentOutOfRangeException(
                nameof(rule),
                rule.Rule.Type,
                "Not an FS-04 §5 rule type."),
        };
    }

    /// <summary>
    /// §5.11's condition at one cell: the engine's typed result, coerced by that section's rule.
    /// </summary>
    /// <param name="rule">The rule, carrying the condition the collector prepared for it.</param>
    /// <param name="cell">The evaluated cell C, whose Δ from the rule's origin the engine applies.</param>
    /// <param name="context">The sheet's services — the accumulator, for Open 43's occurrence.</param>
    /// <returns>Whether the rule matches C.</returns>
    /// <remarks>
    /// <para><b>The coercion is §5.11's, class by class.</b> "Boolean → its value. Number → the rule
    /// matches C exactly when the value is <b>not zero</b> … An <b>Error</b> result does not match C
    /// … A <b>Text</b> result and an <b>Empty</b> result do not match C either, and there the
    /// extension runs out … so the rule counts one <c>approximated</c> occurrence against
    /// <c>F-CF-expression</c>, once, with the row named in the detail, and still renders for the
    /// cells its condition did claim."</para>
    /// <para><b>Once, and the flag is what makes it once.</b> The occurrence is a fact about the
    /// rule discovered at a cell, so it is recorded at the first cell that shows it and not again —
    /// a rule whose condition answers Text at ten thousand cells owes the report one entry, the same
    /// cadence every other FS-04 row uses. <see cref="ReportBuilder"/> would aggregate the count
    /// rather than the locations, which is a number no reader could act on.</para>
    /// <para><b>A cell with no value is a no-match and reports nothing here.</b> The budget that ran
    /// out is §8's and is already W2512's; an engine that could not answer is FS-11 §2.7 (g), whose
    /// per-rule refusal is W2502's. Neither is Open 43's subject, which is a condition that
    /// <em>answered</em> with a class this section does not read.</para>
    /// </remarks>
    private static bool MatchesExpression(CfCompiledRule rule, CellRef cell, CfMatchContext context)
    {
        if (rule.Prepared.Condition is not CfExpressionValues condition)
        {
            // A rule with no prepared condition is one the collector refused, and CfEvaluator skips
            // those before the matcher — so this is the hand-built-rule case, and "not applied"
            // is the answer FS-04 gives it.
            return false;
        }

        return condition.At(cell) switch
        {
            CellValue.Boolean boolean => boolean.Value,
            CellValue.Number number => number.Value != 0,
            CellValue.Text or CellValue.Blank => Open43(rule, context),
            _ => false,
        };
    }

    /// <summary>FS-04 Open 43's Text and Empty sub-items: no match, and one occurrence per rule.</summary>
    private static bool Open43(CfCompiledRule rule, CfMatchContext context)
    {
        if (rule.Prepared.MarkCoerced())
        {
            context.Report.Add(
                Features.F_CF_Expression,
                FeatureStatus.Approximated,
                CfRanges.Locate(context.SheetName, rule.Rule.Ranges),
                CfRuleCollection.ExpressionCoercionDetail);
        }

        return false;
    }

    /// <summary>
    /// §5.2's four text types: the cell's text <c>S</c> against the rule's needle <c>T</c>, both
    /// case-folded, compared ordinally.
    /// </summary>
    /// <param name="rule">The rule; its <c>@text</c> is <c>T</c>.</param>
    /// <param name="value">The cell's cached value.</param>
    /// <param name="text">The sheet's cell-text derivation.</param>
    /// <returns>Whether the rule matches.</returns>
    /// <remarks>
    /// <para><b>The empty needle needs no arm of its own.</b> §5.2: "empty T:
    /// contains/beginsWith/endsWith match every cell including Blank; notContainsText matches
    /// none". Every string — a Blank cell's <c>""</c> included — contains, starts with and ends
    /// with the empty string, so the three positives answer true and the negation answers false
    /// without a special case. A special case is how those four sentences would come to disagree
    /// with the three below.</para>
    /// <para><b>An <em>absent</em> <c>@text</c> is a different thing from an empty one, and §5.2
    /// does not say what it means — FS-04 OPEN-23.</b> The attribute is optional in ECMA-376's
    /// <c>CT_CfRule</c>, so a producer can write a <c>containsText</c> rule that states no needle
    /// at all, and FS-01's reader keeps the two apart: absent reaches
    /// <see cref="CfRule.Text"/> as null, <c>text=""</c> as the empty string. §5.2 defines
    /// <c>T = @text</c> and then says only what an empty <c>T</c> does, so reading the absent case
    /// as empty — which would make such a rule match every cell of its range — is an inference
    /// this module is not allowed to make. The documented fallback is the row's: the rule is not
    /// applied, so it matches nothing, and <c>notContainsText</c> matches nothing either, since
    /// "not applied" is not the same as "its negation fired". It is not silent — the rule is
    /// counted <c>unsupported</c> against <c>F-CF-text-match</c> when the sheet's rules are
    /// collected, with a detail naming the row — but no FS-04 <em>warning</em> code covers the
    /// shape, and whether one is owed is part of OPEN-23's discovery task.</para>
    /// </remarks>
    private static bool MatchesText(CfRule rule, CellValue value, CfCellText text)
    {
        if (rule.Text is not string needle)
        {
            return false;
        }

        string cell = text.Of(value);
        return rule.Type switch
        {
            CfRuleType.ContainsText => CfTextFold.Contains(cell, needle),
            CfRuleType.NotContainsText => !CfTextFold.Contains(cell, needle),
            CfRuleType.BeginsWith => CfTextFold.StartsWith(cell, needle),
            CfRuleType.EndsWith => CfTextFold.EndsWith(cell, needle),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule.Type, "Not an FS-04 §5.2 rule type."),
        };
    }

    /// <summary>
    /// §5.4's two types: <c>duplicateValues</c> matches a key occurring at least twice in the
    /// rule's own range union, <c>uniqueValues</c> a key occurring exactly once.
    /// </summary>
    /// <param name="rule">The rule, carrying the key index the collector built for it.</param>
    /// <param name="value">The cell's cached value.</param>
    /// <returns>Whether the rule matches.</returns>
    /// <remarks>
    /// A Blank or Error cell keys to nothing and so counts zero, which answers false for both types
    /// — §5.4's "never counted and never match", with no arm of its own here for the same reason
    /// the empty needle has none above.
    /// </remarks>
    private static bool MatchesDuplicate(CfCompiledRule rule, CellValue value)
    {
        CfDuplicateKeys keys = rule.Duplicates ?? throw new InvalidOperationException(
            $"A '{rule.Rule.Type}' rule reached FS-04 §5.4's matcher with no key index. "
            + "CfRuleCollection builds one for exactly these two types, so the two decisions are "
            + "the same test and cannot disagree.");

        int count = keys.CountOf(value);
        return rule.Rule.Type == CfRuleType.DuplicateValues ? count >= 2 : count == 1;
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
}
