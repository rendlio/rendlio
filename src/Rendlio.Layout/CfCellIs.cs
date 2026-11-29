using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Which of §5.1's three comparison classes a value is being compared as, after that section's
/// coercions.
/// </summary>
/// <remarks>
/// <para>Blank and Error are not members. §5.1 coerces a blank cell *into* one of these three by the
/// operand's class and refuses an error cell outright, so by the time two values reach
/// <see cref="CfCellIs"/>'s comparison they are one of these or the rule has already stopped.</para>
/// <para>The three are also <em>ordered</em> against one another — §5.1 ranks them
/// <c>Number &lt; Text &lt; Boolean</c> for a comparison across classes — but that order is stated
/// by <c>CfCellIs.Rank</c> rather than carried by this enum's declaration order, so that a member
/// added or moved here for any other reason cannot silently move a measured rule.</para>
/// </remarks>
internal enum CfCompareClass
{
    /// <summary>IEEE-754 doubles, no epsilon (§5.1).</summary>
    Number,

    /// <summary>Strings, ordinal after <see cref="CfTextFold"/>'s fold (§5.1).</summary>
    Text,

    /// <summary>Booleans, ordered FALSE(0) &lt; TRUE(1) (§5.1).</summary>
    Boolean,
}

/// <summary>
/// One side of a §5.1 comparison, after that section's coercions — the cell's value read as the
/// operand's class, or an operand's own value.
/// </summary>
/// <param name="Class">Which member below carries the value.</param>
/// <param name="Number">The number, when <paramref name="Class"/> is <see cref="CfCompareClass.Number"/>.</param>
/// <param name="Text">The string, when <paramref name="Class"/> is <see cref="CfCompareClass.Text"/>.</param>
/// <param name="Boolean">The flag, when <paramref name="Class"/> is <see cref="CfCompareClass.Boolean"/>.</param>
internal readonly record struct CfComparand(
    CfCompareClass Class,
    double Number,
    string Text,
    bool Boolean)
{
    internal static CfComparand OfNumber(double value) => new(CfCompareClass.Number, value, string.Empty, false);

    internal static CfComparand OfText(string value) => new(CfCompareClass.Text, 0, value, false);

    internal static CfComparand OfBoolean(bool value) => new(CfCompareClass.Boolean, 0, string.Empty, value);
}

/// <summary>
/// FS-04 §5.1: the <c>cellIs</c> operand grammar's evaluation, its cell-reference Δ shift, and its
/// comparison table.
/// </summary>
/// <remarks>
/// <para><b>Cached values only</b> (ADR-002, FS-04 §5's disposition). Nothing here evaluates a
/// formula: an operand the parse front classified <see cref="CfOperandKind.Expression"/> — a
/// function, some arithmetic, or the sheet-qualified reference §5.1's last paragraph refuses —
/// makes the whole rule not-applied, reported once as W2501 by
/// <see cref="CfRuleCollection"/> before any cell is looked at. This type only has to agree with
/// that decision, which is what <see cref="RefusedOperand"/> is for.</para>
/// <para><b>Every branch is a sentence of §5.1</b>, and the two the section does *not* state are
/// FS-04 Open 16 (an operator and an operand count that do not pair) and are refused rather than
/// guessed — see <see cref="IsApplicable"/>.</para>
/// </remarks>
internal static class CfCellIs
{
    /// <summary>FS-09 §3 detail for a rule §5.1 cannot evaluate at all (FS-04 Open 16).</summary>
    internal const string ArityDetail =
        "a cellIs rule states no @operator, or a formula-operand count its operator does not take "
        + "(FS-04 §5.1, Open 16); the rule is not applied";

    /// <summary>
    /// FS-09 §3 detail for a computed operand this build cannot evaluate. It names the same cause as
    /// <see cref="CfRuleCollection.ExpressionDetail"/> and for the same reason — §5.1 makes a
    /// computed operand M1 and evaluated, and recalculation is not what it waits for, so a detail
    /// citing M4 would contradict the section it cites.
    /// </summary>
    internal const string ExpressionOperandDetail =
        "a cellIs operand is a function, arithmetic, or a sheet-qualified reference, and no "
        + "conditional-format expression evaluator is integrated in this build, so it was not "
        + "evaluated (FS-04 §5.1); the rule is not applied";

    /// <summary>
    /// The first operand §5.1's grammar refuses, in document order, or <see langword="null"/>.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The operand W2501 quotes, or <see langword="null"/> when every one is admissible.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    /// <remarks>
    /// <para><b>The first, and only the first.</b> §5.1 fixes W2501's cadence on this branch at once
    /// per rule: "rule not applied" is a fact about the rule, settled before any cell is read, so a
    /// rule stating two refused operands is one refusal with one cause to quote.</para>
    /// <para><b>Every operand, not only the ones the operator reads.</b> §5.1 states the operand
    /// grammar over a <c>cellIs</c> rule's operands and does not scope it to the arity, so a
    /// <c>&lt;formula&gt;</c> holding a function or a sheet-qualified reference is a computed operand
    /// wherever it sits. That can only matter on a rule whose count already fails
    /// <see cref="IsApplicable"/> — a surplus operand is a refusal on its own terms (§5.1 reads "do
    /// not pair" symmetrically), so there is no shape in which a <c>&lt;formula&gt;</c> is ignored
    /// here and fatal there. What it decides is which of two true things the report says about a
    /// doubly-broken rule, and while both are still refusals this front picks the computed operand:
    /// it is the more specific fact and the actionable one.</para>
    /// <para><b>And that pick is the half §5.1 has already reversed.</b> The section now evaluates a
    /// computed operand instead of refusing it, so once the front that hands one to an engine lands
    /// there is only one refusal left — the arity — and §5.1 gives a doubly-broken rule to
    /// <c>F-CF-cellis</c> with <see cref="ArityDetail"/>, settled from <c>@operator</c> and the child
    /// count alone before any operand is read. That front moves this paragraph, the doubly-broken
    /// assertions in <c>CfCellIsTests</c> and <c>CfEvaluatorRuleShapeTests</c>, and nothing else: a
    /// rule broken only on the count, and one broken only on the operand, keep the entries they have
    /// today.</para>
    /// </remarks>
    internal static CfOperand? RefusedOperand(CfRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        foreach (CfOperand operand in rule.Operands)
        {
            if (operand.Kind == CfOperandKind.Expression)
            {
                return operand;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether §5.1 can evaluate the rule at all: it names an operator, states exactly as many
    /// operands as that operator takes, and states no operand the grammar refuses.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether the rule is applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    /// <remarks>
    /// <para><b>FS-04 Open 16.</b> §5.1 pairs each operator with an arity and stops there, and both
    /// halves can be absent from a file this engine has to read — §1 lists <c>@operator</c> among
    /// <c>cfRule</c>'s attributes without calling it required, as it does <c>@priority</c>, and
    /// states <c>&lt;formula&gt;</c> as a child appearing 0–3 times. <c>PARSE/cf-blocks-parse</c> block 3
    /// already carries a <c>cellIs</c> rule with an operator and no operand, so the branch is
    /// reachable today. §5.1's documented fallback is a refusal — no match, no claim, no
    /// <c>stopIfTrue</c> truncation — because a missing operand has no value that could be compared
    /// and inventing one (an empty string, a zero) would be this module deciding an Excel question
    /// nobody has measured.</para>
    /// <para><b>Exactly, not at least — §5.1 reads "do not pair" symmetrically.</b> A rule stating
    /// <em>more</em> operands than its operator takes is refused on the same terms as one stating
    /// fewer. "The operator reads the first N and the rest are ignored" is the cheap reading and it
    /// is an inference: §5.1 states an arity and nothing else about the count, and §5's "any
    /// <c>&lt;formula&gt;</c> children … are IGNORED" is <b>not</b> authority for it, being scoped
    /// "For types other than <c>cellIs</c> and <c>expression</c>". Open 16's probe lists the
    /// three-<c>formula</c> shape as one of the four still to be measured, so painting on that
    /// reading would be this module answering the question the row exists to ask.</para>
    /// </remarks>
    internal static bool IsApplicable(CfRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return rule.Operator is CfOperator op
            && rule.Operands.Count == OperandCount(op)
            && RefusedOperand(rule) is null;
    }

    /// <summary>How many operands §5.1 gives an operator: two for the pair, one for the rest.</summary>
    /// <param name="op">The operator.</param>
    /// <returns>1 or 2.</returns>
    internal static int OperandCount(CfOperator op) =>
        op is CfOperator.Between or CfOperator.NotBetween ? 2 : 1;

    /// <summary>
    /// §5.1's Δ shift of a cell-reference operand for one evaluated cell, with the wrap.
    /// </summary>
    /// <param name="operand">The operand; its <see cref="CfOperand.Ref"/> is the address as written.</param>
    /// <param name="anchor">The rule's anchor — the top-left cell of the first range in its sqref.</param>
    /// <param name="cell">The evaluated cell, C.</param>
    /// <returns>The address whose cached value the operand takes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operand"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="operand"/> carries no address.</exception>
    /// <remarks>
    /// <para>§5.1, verbatim: "<c>Δr = C.row − anchor.row</c>, <c>Δc = C.col − anchor.col</c>.
    /// Relative row/column parts shift by Δ; absolute (<c>$</c>) parts do not. Shifted parts wrap
    /// modulo sheet bounds: <c>row' = ((row−1+Δr) mod 1048576) + 1</c>,
    /// <c>col' = ((col−1+Δc) mod 16384) + 1</c> (mod result non-negative)."</para>
    /// <para><b>The non-negative mod is the whole of why this is not one expression.</b> C#'s
    /// <c>%</c> takes the sign of its left operand, so <c>(part − 1 + Δ)</c> below zero would land
    /// on row or column 0. It goes below zero when Δ is <em>negative</em> and the operand's part is
    /// near 1 — not merely when the operand sits above its anchor, which at Δ ≥ 0 is fine. A
    /// negative Δ needs an evaluated cell above or left of the anchor, and the anchor is the
    /// <em>first</em> range's top-left, so it takes a multi-range <c>@sqref</c> whose first range is
    /// below or right of a later one — which <c>CF/cellis-cellref</c> now carries. The arithmetic
    /// runs in <see cref="long"/> so that an address outside the grid, which <see cref="CellRef"/>
    /// is a plain struct and cannot forbid, wraps by this section's rule instead of by
    /// <see cref="int"/> overflow.</para>
    /// </remarks>
    internal static CellRef Shift(CfOperand operand, CellRef anchor, CellRef cell)
    {
        ArgumentNullException.ThrowIfNull(operand);
        if (operand.Ref is not CellRef reference)
        {
            throw new ArgumentException("The operand carries no address to shift.", nameof(operand));
        }

        return new CellRef(
            operand.RowAbsolute ? reference.Row1 : Wrap(reference.Row1, cell.Row1 - anchor.Row1, CellRef.MaxRow),
            operand.ColAbsolute
                ? reference.Col1
                : Wrap(reference.Col1, cell.Col1 - anchor.Col1, CellRef.MaxColumn));
    }

    /// <summary>
    /// §5.1's whole answer for one rule and one cell: does the rule match?
    /// </summary>
    /// <param name="rule">The <c>cellIs</c> rule.</param>
    /// <param name="value">
    /// The cell's cached value — the anchor cell's, for a merged region (§3).
    /// </param>
    /// <param name="cell">
    /// The evaluated cell C, whose Δ from the rule's anchor shifts a cell-reference operand.
    /// </param>
    /// <param name="values">The sheet's cached values, for a cell-reference operand.</param>
    /// <returns>Whether the rule matches.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para><b>C is the evaluated cell even inside a merged region.</b> §3 substitutes exactly one
    /// thing there — "the rule is evaluated against the anchor cell's cached value" — so the value
    /// comes from the anchor and Δ is still measured from C. Composing the two stated rules is what
    /// this is; neither is read as implying more than it says.</para>
    /// <para><b>An operand's referenced cell is read raw.</b> §5.1 says "the referenced cell's
    /// cached value", and §3's merge substitution is scoped to the cell the rule is evaluated
    /// *against*. So a reference landing inside a merged region past its anchor reads the nothing
    /// that is there, which §5.1 then makes Number 0 — the same answer as any other empty cell.</para>
    /// </remarks>
    internal static bool Matches(CfRule rule, CellValue value, CellRef cell, CfSheetValues values)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(values);

        // Open 16, and the payload/kind mismatches a hand-built CfOperand can carry: a rule this
        // section cannot evaluate matches nothing. CfRuleCollection reports it once per rule; the
        // two agree through IsApplicable rather than by both re-deriving the condition.
        if (!IsApplicable(rule) || rule.Operator is not CfOperator op)
        {
            return false;
        }

        // §5.1: "Error in cell: never matches (all operators false)". Ahead of everything else,
        // including notEqual and notBetween — the two operators a reader who skimmed the table
        // would expect an error cell to satisfy.
        if (value is CellValue.Error)
        {
            return false;
        }

        // Every operand the operator takes is resolved BEFORE any of them is compared, and one
        // that cannot be refuses the whole rule for this cell. §5.1's cell-reference paragraph
        // says "Error → rule does not match C" — about the rule, not about the leg the operand
        // sits in — so resolving lazily and letting a failed leg fall into the comparison would
        // make `notBetween` over an error-valued bound come back *true* by negation, which is the
        // opposite of what the section says. The same no-match answer covers an operand whose
        // payload does not match its kind, which the parse front cannot produce and a hand-built
        // record can.
        if (Resolve(rule.Operands[0], rule, cell, values) is not CfComparand first)
        {
            return false;
        }

        if (op is not (CfOperator.Between or CfOperator.NotBetween))
        {
            return Compare(op, Coerce(value, first.Class), first);
        }

        if (Resolve(rule.Operands[1], rule, cell, values) is not CfComparand second)
        {
            return false;
        }

        // §5.1: "between: matches when a ≥ min(op1, op2) AND a ≤ max(op1, op2) — Excel normalises
        // a reversed pair, so `between 5, 1` is `between 1, 5` … `notBetween` is its negation and
        // normalises the same way" (measured, Open 2 resolved). The min/max is Compare's own
        // ordering rather than a second one, so "where the two operands are of different classes,
        // min/max are taken under the same ranking as the bullet above" needs nothing stated here
        // — whichever bound ranks lower is the lower one.
        //
        // A non-finite bound is left where it was written, and does not need moving: IEEE-754
        // leaves NaN unordered, so `first > second` is false and the pair stands — and both legs
        // are false against a NaN bound in either arrangement, which makes `between` false and
        // `notBetween` true whichever end it sits at.
        (CfComparand lower, CfComparand upper) = Compare(CfOperator.GreaterThan, first, second)
            ? (second, first)
            : (first, second);

        // Each leg is then its own cmp(a, b), so each coerces a blank cell by *its* bound's class
        // and each answers the mixed-class row on its own — which is what makes `between "a" AND 5`
        // over a blank cell answerable at all.
        bool between = Compare(CfOperator.GreaterThanOrEqual, Coerce(value, lower.Class), lower)
            && Compare(CfOperator.LessThanOrEqual, Coerce(value, upper.Class), upper);

        return op == CfOperator.Between ? between : !between;
    }

    /// <summary>
    /// The operand's value for this cell: a literal as written, a reference shifted by §5.1's Δ
    /// and read off the sheet.
    /// </summary>
    /// <returns>The comparand, or <see langword="null"/> when the rule must not match C.</returns>
    private static CfComparand? Resolve(CfOperand operand, CfRule rule, CellRef cell, CfSheetValues values) =>
        operand.Kind switch
        {
            CfOperandKind.Number when operand.Number is double number => CfComparand.OfNumber(number),
            CfOperandKind.Text when operand.Str is string text => CfComparand.OfText(text),
            CfOperandKind.Boolean when operand.Bool is bool flag => CfComparand.OfBoolean(flag),

            // §5.1: "anchor = top-left cell of the FIRST range in sqref". A rule whose every sqref
            // token was refused (FS-01 §4.2) has no anchor and covers no cell either, so it cannot
            // be evaluated at one — Δ is undefined rather than zero.
            CfOperandKind.Reference when operand.Ref is not null && rule.Ranges.Count > 0 =>
                OperandValue(values.At(Shift(operand, rule.Ranges[0].From, cell))),

            _ => null,
        };

    /// <summary>§5.1's reading of a referenced cell's cached value.</summary>
    /// <remarks>
    /// "The operand value is the referenced cell's cached value; Blank → Number 0; Error → rule
    /// does not match C." Blank becomes Number 0 <em>flat</em> here, unlike a blank *cell*, which
    /// §5.1 coerces by the operand's class — the section states the two separately and they are
    /// not the same rule.
    /// </remarks>
    private static CfComparand? OperandValue(CellValue value) => value switch
    {
        CellValue.Number number => CfComparand.OfNumber(number.Value),
        CellValue.Text text => CfComparand.OfText(CfMatcher.PlainText(text.Value)),
        CellValue.Boolean boolean => CfComparand.OfBoolean(boolean.Value),
        CellValue.Blank => CfComparand.OfNumber(0),
        _ => null,
    };

    /// <summary>The cell's cached value read as <paramref name="operandClass"/> (§5.1).</summary>
    /// <remarks>
    /// "Blank cell: coerces to Number 0 when b is Number; to "" when b is Text; to FALSE when b is
    /// Boolean." Every other class keeps its own — a Number cell stays a Number against a Text
    /// operand, which is what makes the mixed-class row reachable at all.
    /// </remarks>
    private static CfComparand Coerce(CellValue value, CfCompareClass operandClass) => value switch
    {
        CellValue.Number number => CfComparand.OfNumber(number.Value),
        CellValue.Text text => CfComparand.OfText(CfMatcher.PlainText(text.Value)),
        CellValue.Boolean boolean => CfComparand.OfBoolean(boolean.Value),

        // Blank, and nothing else reaches here: Matches refuses an Error cell before any operand
        // is resolved, so the only class left is the empty one and this arm is §5.1's blank row.
        _ => operandClass switch
        {
            CfCompareClass.Text => CfComparand.OfText(string.Empty),
            CfCompareClass.Boolean => CfComparand.OfBoolean(false),
            _ => CfComparand.OfNumber(0),
        },
    };

    /// <summary>§5.1's comparison table for one operator and two coerced values.</summary>
    private static bool Compare(CfOperator op, CfComparand left, CfComparand right)
    {
        if (left.Class != right.Class)
        {
            // §5.1: "Mixed classes after coercion (e.g. Number vs Text): equal→false,
            // notEqual→true — equality is class-strict. The ordering operators are not: they rank
            // the classes, Number < Text < Boolean … and a mixed comparison returns that ranking
            // rather than false" (measured, Open 1 resolved).
            //
            // Comparing the two ranks answers all six operators at once, equality included: the
            // ranks differ exactly when the classes do, so `equal` comes back false and `notEqual`
            // true out of the same expression that orders the rest. A separate class-strict branch
            // ahead of it would say the same thing twice and could drift.
            //
            // between/notBetween do not reach this — Matches decomposes them into two ordering
            // legs, which is how §5.1's "built from the two ordering comparisons and inherit it"
            // is satisfied with no case of their own.
            return Numbers(op, Rank(left.Class), Rank(right.Class));
        }

        return left.Class switch
        {
            // Ordered FALSE(0) < TRUE(1) (§5.1), which is the numeric comparison on 0 and 1 rather
            // than a second ordering to keep in step with it.
            CfCompareClass.Boolean => Numbers(op, left.Boolean ? 1 : 0, right.Boolean ? 1 : 0),
            CfCompareClass.Text => Texts(op, left.Text, right.Text),
            _ => Numbers(op, left.Number, right.Number),
        };
    }

    /// <summary>
    /// §5.1's rank of a class for a comparison across classes: <c>Number &lt; Text &lt; Boolean</c>.
    /// </summary>
    /// <remarks>
    /// Written out rather than read off <see cref="CfCompareClass"/>'s declaration order. The order
    /// is a measured fact — Open 1, resolved against Excel 16.0.20326.20100, evidence
    /// <c>docs/internal/oracle-probes/FS-04-open-1-8.md</c> §3 — and a member added or moved in that
    /// enum for an unrelated reason must not be able to change it without touching this line.
    /// </remarks>
    private static int Rank(CfCompareClass valueClass) => valueClass switch
    {
        CfCompareClass.Number => 0,
        CfCompareClass.Text => 1,
        _ => 2,
    };

    /// <summary>§5.1: "Number vs Number: IEEE-754 comparison, no epsilon".</summary>
    /// <remarks>
    /// The language operators, not <see cref="double.CompareTo(double)"/>: IEEE-754 leaves NaN
    /// unordered against everything including itself, so every operator but <c>notEqual</c> is
    /// false on it — while <c>CompareTo</c> orders NaN below negative infinity and calls it equal
    /// to itself. FS-01 §4.3 parses a cached <c>v</c> as an invariant round-trip double, which
    /// admits the three non-finite spellings, so this is reachable from a file rather than
    /// theoretical.
    /// </remarks>
    private static bool Numbers(CfOperator op, double left, double right) => op switch
    {
        CfOperator.LessThan => left < right,
        CfOperator.LessThanOrEqual => left <= right,
        CfOperator.Equal => left == right,
        CfOperator.NotEqual => left != right,
        CfOperator.GreaterThanOrEqual => left >= right,
        CfOperator.GreaterThan => left > right,
        _ => throw Undecomposed(op),
    };

    /// <summary>
    /// §5.1: "Text vs Text: ordinal comparison of the two strings after Unicode simple case
    /// folding (culture-invariant)" — through the module's one shared fold, never a second one.
    /// </summary>
    private static bool Texts(CfOperator op, string left, string right)
    {
        int order = CfTextFold.Compare(left, right);
        return op switch
        {
            CfOperator.LessThan => order < 0,
            CfOperator.LessThanOrEqual => order <= 0,
            CfOperator.Equal => order == 0,
            CfOperator.NotEqual => order != 0,
            CfOperator.GreaterThanOrEqual => order >= 0,
            CfOperator.GreaterThan => order > 0,
            _ => throw Undecomposed(op),
        };
    }

    /// <summary>§5.1's wrap: <c>((part − 1 + Δ) mod modulus) + 1</c>, mod result non-negative.</summary>
    private static int Wrap(int part, int delta, int modulus)
    {
        long rest = (part - 1L + delta) % modulus;
        return (int)(rest < 0 ? rest + modulus + 1 : rest + 1);
    }

    private static InvalidOperationException Undecomposed(CfOperator op) => new(
        $"FS-04 §5.1's '{op}' takes two operands and is decomposed into two ordering legs before "
        + "the comparison table is reached.");
}
